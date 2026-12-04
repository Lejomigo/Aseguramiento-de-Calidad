#!/usr/bin/env python3
"""A5 auditor-métricas: datos de Jira -> métricas del plan (Python, sin modelo) -> corte de métricas.

Pieza A5 de la arquitectura agéntica del Equipo 16. No usa IA: calcula con fórmulas fijas y se
puede volver a correr con los mismos datos y dar el mismo resultado.

Entradas
  - Jira, proyecto KAN (toda la información sale de los tickets):
      * defectos de la primera entrega: subtareas de KAN-36 (campos Matriz, Criterio, Severidad);
      * defectos de la inspección INS-C01: subtareas de KAN-258;
      * fallas del CI: tareas con etiqueta ci-auto (A3);
      * casos de prueba: etiqueta caso-de-prueba (A2);
      * revisión de la IA: campo "Revision IA" (Aceptado, Corregido, Rechazado), llenado por A4.
  - Opcional: ci-report.json del último run del CI (resultado de cada prueba, también las que pasan).
  - Opcional: CSV de las matrices de la primera entrega (M-01, M-03, M-04) y de AUD-01 (M-17, M-18).
  - Datos fijos de datos/: catálogo de ítems, indicadores IND-* y defectos de la inspección.

Salidas (carpeta auditor_metricas/salida/)
  - corte_metricas_<fecha>.csv  · una fila por métrica
  - corte_metricas_<fecha>.json · todo el detalle
  - corte_metricas_<fecha>.md / .html · informe desde las plantillas (base para A6)
  - Con --comentar: comentario con la tabla del corte en el ticket "Corte de métricas" de Jira.

Uso
  python auditor_metricas/auditor_metricas.py [--ci ci-report.json] [--matrices m.csv] [--aud01 a.csv]
                                              [--comentar KAN-xxx] [--datos export.json] [--fecha AAAA-MM-DD]
"""
import argparse
import collections
import csv
import datetime as dt
import json
import math
import os
import sys
import unicodedata

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.normpath(os.path.join(AQUI, ".."))
sys.path.insert(0, os.path.join(RAIZ, "herramientas"))
from jira_client import Jira  # noqa: E402

SUBCAR_PREFIJO = {"CO": "Confidencialidad", "IN": "Integridad", "NR": "No Repudio",
                  "RE": "Responsabilidad", "AU": "Autenticidad", "RS": "Resistencia"}
NIVELES = ("unitarias", "integracion", "sistema")
CAMPOS_BASE = ["summary", "status", "labels", "created", "resolutiondate", "duedate",
               "assignee", "parent", "issuetype", "timespent"]


def _sin_acentos(texto):
    return "".join(c for c in unicodedata.normalize("NFD", texto or "") if unicodedata.category(c) != "Mn").lower().strip()


def _leer_json(ruta):
    with open(ruta, encoding="utf-8") as fh:
        return json.load(fh)


def pct(parte, total):
    return round(100 * parte / total, 1) if total else None


# ------------------------------------------------------------------ lectura y normalización
def leer_jira(config):
    jira = Jira.desde_entorno()
    if jira is None:
        raise SystemExit("Faltan JIRA_EMAIL y JIRA_API_TOKEN (o usa --datos con una exportación).")
    campos = jira.campos()
    issues = jira.buscar(f"project = {config['proyecto']} ORDER BY key", CAMPOS_BASE + ids_personalizados(campos, config), maximo=5000)
    return issues, campos, jira


def ids_personalizados(campos_sitio, config):
    por_nombre = {_sin_acentos(c.get("name")): c.get("id") for c in campos_sitio}
    return [por_nombre[_sin_acentos(n)] for n in config["campos"].values() if _sin_acentos(n) in por_nombre]


def valor_campo(valor):
    if valor is None:
        return None
    if isinstance(valor, dict):
        return valor.get("value") or valor.get("name")
    if isinstance(valor, list):
        return ", ".join(filter(None, (valor_campo(v) for v in valor))) or None
    return str(valor)


def normalizar(issues, campos_sitio, config):
    por_nombre = {_sin_acentos(c.get("name")): c.get("id") for c in campos_sitio}
    ids = {clave: por_nombre.get(_sin_acentos(nombre)) for clave, nombre in config["campos"].items()}
    faltan = [config["campos"][k] for k, v in ids.items() if not v]
    tickets = []
    for i in issues:
        f = i.get("fields", {})
        etiquetas = set(f.get("labels") or [])
        items = sorted(e for e in etiquetas if e.startswith("SEG-"))
        subcar = valor_campo(f.get(ids["subcaracteristica"])) if ids["subcaracteristica"] else None
        if not subcar and items and items[0][4:6] in SUBCAR_PREFIJO:
            subcar = SUBCAR_PREFIJO[items[0][4:6]]
        estado = f.get("status") or {}
        tickets.append({
            "clave": i.get("key"),
            "resumen": f.get("summary") or "",
            "tipo": ((f.get("issuetype") or {}).get("name") or ""),
            "etiquetas": etiquetas,
            "items": items,
            "defectos": sorted(e for e in etiquetas if e.startswith("D-")),
            "nivel": next((n for n in NIVELES if n in etiquetas), None),
            "padre": (f.get("parent") or {}).get("key"),
            "cerrado": (estado.get("statusCategory") or {}).get("key") == "done",
            "estado": estado.get("name", ""),
            "responsable": (f.get("assignee") or {}).get("displayName"),
            "vence": f.get("duedate"),
            "resuelto": (f.get("resolutiondate") or "")[:10] or None,
            "horas": round((f.get("timespent") or 0) / 3600, 2),
            "subcar": subcar,
            "severidad": valor_campo(f.get(ids["severidad"])) if ids["severidad"] else None,
            "revision_ia": valor_campo(f.get(ids["revision_ia"])) if ids["revision_ia"] else None,
            "matriz": valor_campo(f.get(ids["matriz"])) if ids["matriz"] else None,
            "criterio": valor_campo(f.get(ids["criterio"])) if ids["criterio"] else None,
        })
    return tickets, faltan


# ------------------------------------------------------------------ cálculo
class Corte:
    def __init__(self, config):
        self.config = config
        self.filas = []

    def agregar(self, codigo, nombre, valor, unidad="%", fuente="", nota="", detalle=None):
        umbral = self.config["umbrales"].get(codigo, {})
        operador, limite = umbral.get("operador"), umbral.get("valor")
        cumple = None
        if isinstance(valor, (int, float)) and limite is not None:
            cumple = {"<": valor < limite, "<=": valor <= limite, ">": valor > limite, ">=": valor >= limite}[operador]
        self.filas.append({
            "codigo": codigo, "nombre": nombre, "valor": valor, "unidad": unidad,
            "umbral": f"{operador} {limite}{'' if unidad != '%' else ' %'}" if limite is not None else "descriptiva",
            "cumple": cumple, "fuente": fuente, "nota": nota, "detalle": detalle,
        })


def distribucion(tickets, clave):
    conteo = collections.Counter(t[clave] or "sin dato" for t in tickets)
    total = sum(conteo.values())
    return [{"grupo": g, "n": n, "pct": pct(n, total), "prioriza": (pct(n, total) or 0) > 30}
            for g, n in conteo.most_common()]


def pearson(xs, ys):
    n = len(xs)
    if n < 3:
        return None
    mx, my = sum(xs) / n, sum(ys) / n
    sxy = sum((x - mx) * (y - my) for x, y in zip(xs, ys))
    sx = math.sqrt(sum((x - mx) ** 2 for x in xs))
    sy = math.sqrt(sum((y - my) ** 2 for y in ys))
    return round(sxy / (sx * sy), 3) if sx and sy else None


def calcular(tickets, config, datos, ci, matrices, aud01, corte_fecha):
    c = Corte(config)
    padres = config["padres"]
    lb = config["lineas_base"]
    e1 = [t for t in tickets if t["padre"] == padres["entrega1"]]
    ins = [t for t in tickets if t["padre"] == padres["inspeccion"]]
    fallas = [t for t in tickets if "ci-auto" in t["etiquetas"]]
    casos = [t for t in tickets if {"caso", "caso-de-prueba"} & set(t["etiquetas"]) or t["resumen"].lower().startswith(("caso", "[cp"))] 
    defectos_ins = datos["defectos"]["defectos"]
    mayores = {d["id"] for d in defectos_ins if d["mayor"]}
    resultados_ci = (ci or {}).get("tests", {}).get("results", [])

    # --- M-01, M-03, M-04: matrices de la primera entrega (los ✓ no están en Jira)
    if matrices:
        evaluadas = [m for m in matrices if m["resultado"] in ("✓", "✗", "si", "no", "cumple", "no cumple")]
        ok = [m for m in evaluadas if m["resultado"] in ("✓", "si", "cumple")]
        por_art = collections.defaultdict(lambda: [0, 0])
        for m in evaluadas:
            por_art[m.get("artefacto") or "?"][0 if m in ok else 1] += 1
        c.agregar("M-01", "Índice de cumplimiento (IC)", pct(len(ok), len(evaluadas)), fuente="CSV de matrices",
                  detalle={a: pct(v[0], sum(v)) for a, v in por_art.items()})
        especs = collections.defaultdict(lambda: {"x": 0, "palabras": 0})
        for m in evaluadas:
            e = especs[(m.get("artefacto"), m.get("especificacion"))]
            e["x"] += 0 if m in ok else 1
            e["palabras"] = int(m.get("palabras") or 0) or e["palabras"]
        c.agregar("M-03", "Densidad de defectos por especificación",
                  round(sum(e["x"] for e in especs.values()) / len(especs), 2) if especs else None, unidad="✗/espec.",
                  fuente="CSV de matrices")
        con_palabras = [e for e in especs.values() if e["palabras"]]
        c.agregar("M-04", "Tamaño de la especificación frente a defectos (r de Pearson)",
                  pearson([e["palabras"] for e in con_palabras], [e["x"] for e in con_palabras]), unidad="r",
                  fuente="CSV de matrices", nota="|r| ≥ 0,5 se reporta como relación relevante")
    else:
        for cod, nombre in (("M-01", "Índice de cumplimiento (IC)"), ("M-03", "Densidad de defectos por especificación"),
                            ("M-04", "Tamaño de la especificación frente a defectos")):
            c.agregar(cod, nombre, lb.get(cod), unidad="", fuente="línea base del plan",
                      nota="No se recalcula: los ✓ de las matrices no están en Jira (pasar --matrices para recalcular)")

    # --- M-02: defectos por criterio, subcaracterística y severidad
    c.agregar("M-02", "Defectos por criterio, subcaracterística y severidad",
              f"{len(e1)} (entrega 1) · {len(ins)} (inspección en Jira) · {len(fallas)} (fallas CI)", unidad="",
              fuente="Jira", nota="Un grupo con más del 30 % se prioriza",
              detalle={"entrega1_por_criterio": distribucion(e1, "criterio"),
                       "entrega1_por_severidad": distribucion(e1, "severidad"),
                       "entrega1_por_matriz": distribucion(e1, "matriz"),
                       "fallas_ci_por_subcaracteristica": distribucion(fallas, "subcar"),
                       "inspeccion_por_subcaracteristica": distribucion(ins, "subcar") if ins else
                       [{"grupo": g, "n": n, "pct": pct(n, len(defectos_ins)), "prioriza": pct(n, len(defectos_ins)) > 30}
                        for g, n in collections.Counter(d["subcaracteristica"] for d in defectos_ins).most_common()]})

    c.agregar("M-05", "Concordancia entre revisores", lb.get("M-05"), unidad="", fuente="línea base del plan",
              nota="Necesita las copias individuales de las matrices; no está en Jira")

    # --- M-06: eficiencia por técnica (defectos ÷ horas)
    eficiencia = {}
    for tecnica in config["tecnicas"]:
        con_etiqueta = [t for t in tickets if tecnica in t["etiquetas"]]
        horas = sum(t["horas"] for t in con_etiqueta)
        hallazgos = [t for t in con_etiqueta if t in fallas or t in ins or t in e1 or t["defectos"]]
        if tecnica == "inspeccion" and not hallazgos:
            hallazgos = ins
        eficiencia[tecnica] = {"hallazgos": len(hallazgos), "horas": round(horas, 1),
                               "por_hora": round(len(hallazgos) / horas, 2) if horas else None}
    c.agregar("M-06", "Eficiencia por técnica (defectos ÷ horas)",
              "; ".join(f"{k}: {v['por_hora']}" for k, v in eficiencia.items() if v["por_hora"] is not None) or None,
              unidad="", fuente="Jira (horas registradas y etiqueta de técnica)",
              nota="Línea base; depende de que cada tarea tenga la etiqueta de su técnica y horas registradas",
              detalle=eficiencia)

    # --- M-07: cumplimiento del cronograma
    vencidas = [t for t in tickets if t["vence"] and t["vence"] <= corte_fecha]
    a_tiempo = [t for t in vencidas if t["cerrado"] and t["resuelto"] and t["resuelto"] <= t["vence"]]
    c.agregar("M-07", "Cumplimiento del cronograma", pct(len(a_tiempo), len(vencidas)), fuente="Jira (vencimiento y resolución)",
              nota=f"{len(a_tiempo)} cerradas a tiempo de {len(vencidas)} vencidas al {corte_fecha}",
              detalle={"no_cumplidas": [t["clave"] for t in vencidas if t not in a_tiempo]})

    for cod, nombre in (("M-08", "Densidad de defectos del código"), ("M-09", "Cobertura de la inspección"),
                        ("M-11", "Aporte de la automatización y coincidencia")):
        c.agregar(cod, nombre, lb.get(cod), unidad="", fuente="informe de inspección INS-C01", nota="Valor documentado; no cambia")

    # --- M-10: proporción de defectos mayores de la inspección
    c.agregar("M-10", "Proporción de defectos mayores (severidad 4 o 5)", pct(len(mayores), len(defectos_ins)),
              fuente="datos/defectos_inspeccion.json (INS-C01)", nota=f"{len(mayores)} de {len(defectos_ins)}")

    # --- M-12: tasa de escape
    nuevos_jira = {t["clave"] for t in fallas if "hallazgo-nuevo" in t["etiquetas"]}
    nuevos_ci = {r["name"] for r in resultados_ci if r["outcome"] == "failed" and not r.get("defect")}
    nuevos = len(nuevos_ci) if resultados_ci else len(nuevos_jira)
    c.agregar("M-12", "Tasa de escape", pct(nuevos, len(defectos_ins) + nuevos),
              fuente="ci-report.json" if resultados_ci else "Jira (etiqueta hallazgo-nuevo)",
              nota=f"{nuevos} defectos nuevos en pruebas dinámicas ÷ ({len(defectos_ins)} de la inspección + {nuevos})")

    c.agregar("M-13", "Cierre de dudas del walkthrough", lb.get("M-13"), unidad="", fuente="informe del walkthrough WT-01",
              nota="Valor documentado; se actualiza si se cierran las 4 dudas pendientes")

    # --- M-14: cobertura de las pruebas de seguridad
    if casos:
        planificados, ejecutados, fuente14 = len(casos), sum(1 for t in casos if t["cerrado"]), "Jira (casos de A2)"
    elif resultados_ci:
        planificados = len(resultados_ci)
        ejecutados = sum(1 for r in resultados_ci if r["outcome"] in ("passed", "failed"))
        fuente14 = "ci-report.json (suite automática)"
    else:
        planificados = ejecutados = 0
        fuente14 = "sin datos"
    c.agregar("M-14a", "Cobertura: casos ejecutados ÷ planificados", pct(ejecutados, planificados), fuente=fuente14,
              nota=f"{ejecutados} de {planificados}")
    probados = {r["defect"] for r in resultados_ci if r.get("defect")} | {d for t in casos + fallas for d in t["defectos"]}
    c.agregar("M-14b", "Cobertura: defectos mayores con caso de prueba", pct(len(mayores & probados), len(mayores)),
              fuente="ci-report.json + Jira", nota="Sin caso: " + (", ".join(sorted(mayores - probados)) or "ninguno"))

    # --- M-15: confirmación dinámica
    ejecutadas = [r for r in resultados_ci if r.get("defect") and r["outcome"] in ("passed", "failed")]
    defectos_probados = {r["defect"] for r in ejecutadas}
    reproducidos = {r["defect"] for r in ejecutadas if r["outcome"] == "failed"}
    c.agregar("M-15", "Confirmación dinámica", pct(len(reproducidos), len(defectos_probados)) if resultados_ci else None,
              fuente="ci-report.json", nota=f"Reproducidos: {', '.join(sorted(reproducidos)) or 'ninguno'} de {len(defectos_probados)} probados")

    c.agregar("M-16", "Controlabilidad de acceso (endpoints y rutas con D1 a D6)", None, fuente="registro de pruebas",
              nota="Pendiente: necesita el inventario de endpoints y rutas de D1 a D6")

    # --- M-17 y M-18: auditoría AUD-01
    if aud01:
        resultados = collections.Counter(a["resultado"].upper() for a in aud01)
        conformes = resultados["C"]
        nc = sum(n for k, n in resultados.items() if k.startswith("NC"))
        c.agregar("M-17", "Índice de conformidad de la auditoría", pct(conformes, conformes + nc), fuente="CSV de AUD-01",
                  nota=f"{conformes} conformes, {nc} no conformidades; NC mayores abiertas: {resultados['NC-M']}")
        total_h = sum(n for k, n in resultados.items() if k not in ("C", "NA", "N/A"))
        c.agregar("M-18", "Hallazgos de auditoría por tipo", "; ".join(f"{k}: {n}" for k, n in resultados.items() if k not in ("C", "NA", "N/A")),
                  unidad="", fuente="CSV de AUD-01",
                  detalle={k: pct(n, total_h) for k, n in resultados.items() if k not in ("C", "NA", "N/A")})
    else:
        c.agregar("M-17", "Índice de conformidad de la auditoría", None, fuente="AUD-01", nota="Pendiente: la auditoría aún no se ejecuta")
        c.agregar("M-18", "Hallazgos de auditoría por tipo", None, unidad="", fuente="AUD-01", nota="Pendiente: la auditoría aún no se ejecuta")

    # --- M-19: corrección verificada (las fallas del CI se cierran cuando la confirmación pasa)
    fallas_mayores = [t for t in fallas if set(t["defectos"]) & mayores]
    c.agregar("M-19", "Corrección verificada (mayores aparte)", pct(sum(1 for t in fallas_mayores if t["cerrado"]), len(fallas_mayores)),
              fuente="Jira (fallas ci-auto)",
              nota=f"Todas: {sum(1 for t in fallas if t['cerrado'])} de {len(fallas)} cerradas; "
                   f"mayores: {sum(1 for t in fallas_mayores if t['cerrado'])} de {len(fallas_mayores)}")

    # --- M-20: completitud del registro de esfuerzo
    asignados = {t["responsable"] for t in tickets if t["responsable"]}
    con_horas = {t["responsable"] for t in tickets if t["responsable"] and t["horas"] > 0}
    c.agregar("M-20", "Completitud del registro de esfuerzo", pct(len(con_horas), len(asignados)), fuente="Jira (horas registradas)",
              nota="Sin horas: " + (", ".join(sorted(asignados - con_horas)) or "nadie"))

    c.agregar("M-21", "Tamaño del archivo frente a defectos (ρ de Spearman)", None, unidad="", fuente="matriz de inspección",
              nota="Pendiente: necesita la matriz de inspección con archivo y línea de cada defecto")

    # --- Revisión de la IA (A4)
    revisados = [t for t in tickets if t["revision_ia"] and "ci-auto" not in t["etiquetas"]]
    conteo_ia = collections.Counter(_sin_acentos(t["revision_ia"]) for t in revisados)
    n_ia = conteo_ia["aceptado"] + conteo_ia["corregido"] + conteo_ia["rechazado"]
    por_agente = {}
    for t in revisados:
        agente = next((e for e in t["etiquetas"] if e.startswith("agente-")), "sin agente")
        por_agente.setdefault(agente, collections.Counter())[_sin_acentos(t["revision_ia"])] += 1
    ia = {
        "revisados": n_ia, "aceptados": conteo_ia["aceptado"], "corregidos": conteo_ia["corregido"],
        "rechazados": conteo_ia["rechazado"],
        "tasa_rechazo": pct(conteo_ia["rechazado"], n_ia), "tasa_correccion": pct(conteo_ia["corregido"], n_ia),
        "tasa_aceptacion": pct(conteo_ia["aceptado"], n_ia),
        "por_agente": {a: {**v, "tasa_rechazo": pct(v["rechazado"], sum(v.values()))} for a, v in por_agente.items()},
    }
    c.agregar("IA-RECHAZO", "Tasa de rechazo de la IA", ia["tasa_rechazo"], fuente="Jira (campo Revision IA)",
              nota=f"{ia['rechazados']} rechazados de {n_ia} revisados; corrección {ia['tasa_correccion']} %; "
                   "las fallas del CI no cuentan y los tickets sin Revision IA quedan fuera")

    # --- Cobertura de los 34 ítems
    seleccionados = {i["id"] for i in datos["catalogo"]["items"] if i["seleccionado"]}
    con_prueba = {r["item"] for r in resultados_ci} | {i for t in casos + fallas for i in t["items"]}
    cubiertos = seleccionados & con_prueba
    c.agregar("COB-34", "Cobertura de los 34 ítems de la tabla de especificaciones", pct(len(cubiertos), len(seleccionados)),
              fuente="ci-report.json + Jira", nota=f"{len(cubiertos)} de {len(seleccionados)} con al menos una prueba o caso",
              detalle={"sin_cubrir": sorted(seleccionados - con_prueba)})

    # --- Indicadores IND-* (aproximación por ítem con los resultados de las pruebas)
    por_item = collections.defaultdict(list)
    for r in resultados_ci:
        if r["outcome"] in ("passed", "failed"):
            por_item[r["item"]].append(r["outcome"])
    for t in fallas:  # sin ci-report, una falla abierta marca el ítem como no conforme
        for i in t["items"]:
            if not resultados_ci and not t["cerrado"]:
                por_item[i].append("failed")
    indicadores = []
    for ind in datos["indicadores"]["indicadores"]:
        evaluados = [i for i in ind["items"] if por_item.get(i)]
        conformes = [i for i in evaluados if all(o == "passed" for o in por_item[i])]
        indicadores.append({**ind, "evaluados": evaluados, "conformes": conformes,
                            "valor": round(len(conformes) / len(evaluados), 2) if evaluados else None})

    def orden(fila):
        cod = fila["codigo"]
        if cod.startswith("M-"):
            return (0, int(cod[2:4]), cod)
        return (1, 0, cod)
    c.filas.sort(key=orden)

    return {
        "fecha": corte_fecha,
        "metricas": c.filas,
        "ia": ia,
        "indicadores": indicadores,
        "conteos": {"tickets": len(tickets), "entrega1": len(e1), "inspeccion_en_jira": len(ins),
                    "fallas_ci": len(fallas), "casos": len(casos), "resultados_ci": len(resultados_ci)},
        "con_umbral": sum(1 for f in c.filas if f["cumple"] is not None),
        "cumplen": sum(1 for f in c.filas if f["cumple"]),
    }


# ------------------------------------------------------------------ salidas
def fmt_valor(f):
    v = f["valor"]
    if v is None:
        return "pendiente"
    if isinstance(v, (int, float)):
        return f"{v} {f['unidad']}".strip()
    return str(v)


def guardar(resultado, carpeta, origen):
    from jinja2 import Environment, FileSystemLoader, select_autoescape
    os.makedirs(carpeta, exist_ok=True)
    base = os.path.join(carpeta, f"corte_metricas_{resultado['fecha']}")
    with open(base + ".csv", "w", newline="", encoding="utf-8-sig") as fh:
        w = csv.writer(fh)
        w.writerow(["codigo", "nombre", "valor", "umbral", "cumple", "fuente", "nota"])
        for f in resultado["metricas"]:
            w.writerow([f["codigo"], f["nombre"], fmt_valor(f), f["umbral"],
                        "" if f["cumple"] is None else ("sí" if f["cumple"] else "no"), f["fuente"], f["nota"]])
    with open(base + ".json", "w", encoding="utf-8") as fh:
        json.dump(resultado, fh, ensure_ascii=False, indent=2)
    env = Environment(loader=FileSystemLoader(os.path.join(AQUI, "plantillas")),
                      autoescape=select_autoescape(["html"]), trim_blocks=True, lstrip_blocks=True)
    env.filters["valor"] = fmt_valor
    contexto = {"r": resultado, "origen": origen, "generado": dt.datetime.now().strftime("%Y-%m-%d %H:%M")}
    for plantilla, ext in (("corte_metricas.md.j2", "md"), ("corte_metricas.html.j2", "html")):
        with open(f"{base}.{ext}", "w", encoding="utf-8") as fh:
            fh.write(env.get_template(plantilla).render(**contexto))
    return base


def comentario_wiki(resultado):
    lineas = [f"h3. Corte de métricas · {resultado['fecha']}",
              f"Generado por A5 auditor-métricas (Python, sin IA). Cumplen su umbral {resultado['cumplen']} de {resultado['con_umbral']} métricas con umbral.",
              "", "||Código||Métrica||Valor||Umbral||Cumple||"]
    for f in resultado["metricas"]:
        cumple = "—" if f["cumple"] is None else ("(/) sí" if f["cumple"] else "(x) no")
        lineas.append(f"|{f['codigo']}|{f['nombre']}|{fmt_valor(f)}|{f['umbral']}|{cumple}|")
    lineas += ["", "||Indicador||Subcaracterística||Valor (0 a 1)||Ítems evaluados||"]
    for i in resultado["indicadores"]:
        lineas.append(f"|{i['id']}|{i['subcaracteristica']}|{i['valor'] if i['valor'] is not None else 'sin datos'}|"
                      f"{len(i['evaluados'])} de {len(i['items'])}|")
    return "\n".join(lineas)


def leer_csv(ruta):
    with open(ruta, encoding="utf-8-sig") as fh:
        return [{(k or "").strip().lower(): (v or "").strip() for k, v in fila.items()} for fila in csv.DictReader(fh)]


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--datos", help="exportación JSON {issues, fields} en lugar de leer Jira")
    p.add_argument("--ci", help="ci-report.json del último run del CI")
    p.add_argument("--matrices", help="CSV de matrices: matriz,artefacto,criterio,especificacion,resultado,palabras")
    p.add_argument("--aud01", help="CSV de AUD-01: criterio,resultado (C, NC-M, NC-m, OBS, NA)")
    p.add_argument("--comentar", help="clave del ticket 'Corte de métricas' donde dejar el resultado")
    p.add_argument("--fecha", help="fecha de corte AAAA-MM-DD (por defecto, hoy)")
    p.add_argument("--salida", default=os.path.join(AQUI, "salida"))
    a = p.parse_args()

    config = _leer_json(os.path.join(AQUI, "config.json"))
    datos = {nombre: _leer_json(os.path.join(RAIZ, "datos", f"{archivo}.json"))
             for nombre, archivo in (("catalogo", "catalogo_items"), ("indicadores", "indicadores"),
                                     ("defectos", "defectos_inspeccion"))}
    jira = None
    if a.datos:
        export = _leer_json(a.datos)
        issues, campos_sitio = export.get("issues", []), export.get("fields", [])
        origen = f"exportación {os.path.basename(a.datos)}"
    else:
        issues, campos_sitio, jira = leer_jira(config)
        origen = f"Jira, proyecto {config['proyecto']}"
    tickets, faltan = normalizar(issues, campos_sitio, config)
    if faltan:
        print(f"::warning::No se encontraron estos campos en Jira: {', '.join(faltan)}")

    ci = _leer_json(a.ci) if a.ci and os.path.exists(a.ci) else None
    resultado = calcular(tickets, config, datos, ci, leer_csv(a.matrices) if a.matrices else None,
                         leer_csv(a.aud01) if a.aud01 else None, a.fecha or dt.date.today().isoformat())
    resultado["campos_faltantes"] = faltan
    base = guardar(resultado, a.salida, origen + (" + ci-report.json" if ci else ""))
    print(f"Corte {resultado['fecha']}: {resultado['cumplen']} de {resultado['con_umbral']} métricas con umbral lo cumplen")
    print("  ->", base + ".{csv,json,md,html}")

    destino = a.comentar or config.get("ticket_corte")
    if destino:
        cliente = jira or Jira.desde_entorno()
        if cliente:
            cliente.comentar(destino, comentario_wiki(resultado))
            print(f"  -> comentario en {destino}")
        else:
            print("::warning::Sin credenciales de Jira: no se dejó el comentario del corte")
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(base + ".md", encoding="utf-8") as src, open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as dst:
            dst.write(src.read())


if __name__ == "__main__":
    main()
