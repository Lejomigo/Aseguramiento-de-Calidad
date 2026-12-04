#!/usr/bin/env python3
"""Metricas del CI de Booksy UCAB (Equipo 16).

Convierte las salidas de las herramientas en JSON, las une en un solo
reporte y lo envia a Jira Automation. Solo usa la biblioteca estandar.

Subcomandos:
  kv      OUT clave=valor ...           guarda pares clave=valor (enteros si se puede)
  audit   AUDIT_JSON OUT                resume `npm audit --json`
  eslint  ESLINT_JSON OUT               resume `eslint -f json`
  nuget   NUGET_JSON OUT                resume `dotnet list package --vulnerable --format json`
  trx     RESULTS_DIR OUT               resume los .trx y la cobertura de `dotnet test`
  zap     ZAP_DIR OUT                   resume los reportes JSON de OWASP ZAP (zap-baseline)
  merge   METRICS_DIR OUT               une todo, calcula el estado y escribe el resumen
  notify  REPORT_JSON                   envia el reporte al webhook de Jira Automation
"""
import glob
import hashlib
import json
import os
import re
import sys
import urllib.request
import xml.etree.ElementTree as ET

TRX_NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}

# Convencion de nombres de las pruebas (ver README del CI):
#   espacio de nombres  -> nivel  (Unitarias / Integracion / Sistema)
#   nombre del metodo   -> item de la tabla de especificaciones (SEG_CO_05)
#                          y, si aplica, defecto de la inspeccion (D01)
NIVELES = [
    (re.compile(r"unit", re.I), "unitarias"),
    (re.compile(r"integra", re.I), "integracion"),
    (re.compile(r"sistema|system|e2e", re.I), "sistema"),
]
ITEM_RE = re.compile(r"SEG[_-]?([A-Z]{2})[_-]?(\d{2})")
# Valores del campo desplegable "Subcaracterística" de Jira (proyecto KAN)
SUBCARACTERISTICA = {
    "CO": "Confidencialidad", "IN": "Integridad", "NR": "No Repudio",
    "RE": "Responsabilidad", "AU": "Autenticidad", "RS": "Resistencia",
}
DEFECTO_RE = re.compile(r"(?:^|[_.\s])D[_-]?(\d{2})(?=[_.\s(]|$)")


def _load(path, default=None):
    try:
        with open(path, encoding="utf-8-sig") as fh:
            return json.load(fh)
    except (OSError, ValueError):
        return default


def _save(path, data):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(data, fh, ensure_ascii=False, indent=2)


def _num(value):
    try:
        return int(value)
    except ValueError:
        return value


def cmd_kv(out, *pairs):
    data = {}
    for pair in pairs:
        key, _, value = pair.partition("=")
        data[key] = _num(value)
    _save(out, data)


def cmd_audit(src, out):
    raw = _load(src, {}) or {}
    vulns = (raw.get("metadata") or {}).get("vulnerabilities") or {}
    keys = ("critical", "high", "moderate", "low", "info", "total")
    _save(out, {"npmAudit": {k: int(vulns.get(k, 0)) for k in keys}})


def cmd_eslint(src, out):
    files = _load(src, []) or []
    errors = warnings = fatal = 0
    reglas = {}
    for f in files:
        errors += f.get("errorCount", 0)
        warnings += f.get("warningCount", 0)
        for m in f.get("messages", []):
            if m.get("fatal"):
                fatal += 1
            rule = m.get("ruleId") or "parse-error"
            reglas[rule] = reglas.get(rule, 0) + 1
    security = sum(v for k, v in reglas.items() if k.startswith("security/"))
    _save(out, {"eslint": {
        "files": len(files),
        "errors": errors,
        "warnings": warnings,
        "parseErrors": fatal,
        "noConsole": reglas.get("no-console", 0),
        "vHtml": reglas.get("vue/no-v-html", 0),
        "eval": reglas.get("no-eval", 0) + reglas.get("no-implied-eval", 0),
        "securityPlugin": security,
        "byRule": dict(sorted(reglas.items(), key=lambda kv: -kv[1])),
    }})


def cmd_nuget(src, out):
    raw = _load(src, {}) or {}
    por_severidad = {}
    paquetes = set()
    for proj in raw.get("projects", []):
        for fw in proj.get("frameworks", []):
            for grupo in ("topLevelPackages", "transitivePackages"):
                for pkg in fw.get(grupo, []):
                    for v in pkg.get("vulnerabilities", []):
                        sev = (v.get("severity") or "unknown").lower()
                        por_severidad[sev] = por_severidad.get(sev, 0) + 1
                        paquetes.add(pkg.get("id"))
    _save(out, {"nugetVulnerable": {"packages": len(paquetes), **por_severidad}})


ZAP_RIESGO = {"3": "high", "2": "medium", "1": "low", "0": "info"}


def cmd_zap(zap_dir, out):
    conteo = {"high": 0, "medium": 0, "low": 0, "info": 0}
    alertas = []
    reportes = sorted(glob.glob(os.path.join(zap_dir, "*.json")))
    for path in reportes:
        datos = _load(path, {}) or {}
        objetivo = os.path.splitext(os.path.basename(path))[0].replace("zap-", "")
        for sitio in datos.get("site", []):
            for a in sitio.get("alerts", []):
                riesgo = ZAP_RIESGO.get(str(a.get("riskcode", "0")), "info")
                conteo[riesgo] += 1
                alertas.append({
                    "target": objetivo,
                    "risk": riesgo,
                    "name": a.get("name") or a.get("alert", ""),
                    "pluginId": a.get("pluginid"),
                    "instances": int(a.get("count") or len(a.get("instances", [])) or 0),
                })
    orden = {"high": 0, "medium": 1, "low": 2, "info": 3}
    alertas.sort(key=lambda x: (orden[x["risk"]], x["target"], x["name"]))
    _save(out, {"zap": {"reports": len(reportes), **conteo, "alerts": alertas}})


def _nivel(nombre):
    espacio = nombre.split("(")[0].rsplit(".", 1)[0] if "." in nombre else nombre
    for regex, nivel in NIVELES:
        if regex.search(espacio):
            return nivel
    return "sin-nivel"


def cmd_trx(results_dir, out):
    total = {"total": 0, "passed": 0, "failed": 0, "skipped": 0}
    por_nivel = {}
    por_item = {}
    resultados = []
    fallas = []
    archivos = glob.glob(os.path.join(results_dir, "**", "*.trx"), recursive=True)
    for trx in archivos:
        root = ET.parse(trx).getroot()
        for r in root.iterfind(".//t:UnitTestResult", TRX_NS):
            nombre = r.get("testName", "")
            outcome = r.get("outcome", "")
            estado = {"Passed": "passed", "Failed": "failed"}.get(outcome, "skipped")
            nivel = _nivel(nombre)
            m = ITEM_RE.search(nombre)
            item = f"SEG-{m.group(1)}-{m.group(2)}" if m else "sin-item"
            subcar = SUBCARACTERISTICA.get(m.group(1)) if m else None
            d = DEFECTO_RE.search(nombre)
            defecto = f"D-{d.group(1)}" if d else None

            total["total"] += 1
            total[estado] += 1
            for tabla, clave in ((por_nivel, nivel), (por_item, item)):
                fila = tabla.setdefault(clave, {"total": 0, "passed": 0, "failed": 0, "skipped": 0})
                fila["total"] += 1
                fila[estado] += 1
            resultados.append({"name": nombre, "item": item, "subcaracteristica": subcar,
                               "level": nivel, "defect": defecto, "outcome": estado})

            if estado == "failed":
                msg_el = r.find(".//t:ErrorInfo/t:Message", TRX_NS)
                mensaje = (msg_el.text or "").strip() if msg_el is not None else ""
                clave = "ci-" + hashlib.sha1(nombre.encode()).hexdigest()[:8]
                fallas.append({
                    "key": clave,
                    "name": nombre,
                    "shortName": nombre[len(nombre.split("(")[0].rsplit(".", 1)[0]) + 1:][:120],
                    "level": nivel,
                    "item": item,
                    "subcaracteristica": subcar or "",
                    "defect": defecto,
                    # para la regla de Jira: etiqueta y texto siempre con valor
                    "defectLabel": defecto or "hallazgo-nuevo",
                    "defectText": defecto or "ninguno (hallazgo nuevo de la fase dinámica)",
                    "message": mensaje[:500],
                })

    cobertura = None
    xml = glob.glob(os.path.join(results_dir, "**", "coverage.cobertura.xml"), recursive=True)
    if xml:
        lineas = [float(ET.parse(p).getroot().get("line-rate", 0)) for p in xml]
        cobertura = round(100 * max(lineas), 1)

    ejecutadas = total["passed"] + total["failed"]
    _save(out, {"tests": {
        "present": bool(archivos),
        **total,
        "passRate": round(100 * total["passed"] / ejecutadas, 1) if ejecutadas else None,
        "byLevel": por_nivel,
        "byItem": por_item,
        "lineCoverage": cobertura,
        "results": resultados,
    }, "failedTests": fallas})


def _contexto():
    msg = os.environ.get("COMMIT_MESSAGE", "")
    servidor = os.environ.get("GITHUB_SERVER_URL", "https://github.com")
    repo = os.environ.get("GITHUB_REPOSITORY", "")
    run_id = os.environ.get("GITHUB_RUN_ID", "")
    filtro = os.environ.get("FILTRO", "").strip()
    return {
        "mode": "confirmacion" if filtro else "regresion",
        "filter": filtro,
        "repo": repo,
        "commit": os.environ.get("GITHUB_SHA", "")[:7],
        "branch": os.environ.get("GITHUB_REF_NAME", ""),
        "event": os.environ.get("GITHUB_EVENT_NAME", ""),
        "actor": os.environ.get("GITHUB_ACTOR", ""),
        "runNumber": _num(os.environ.get("GITHUB_RUN_NUMBER", "0")),
        "runUrl": f"{servidor}/{repo}/actions/runs/{run_id}",
        "commitMessage": msg.splitlines()[0][:200] if msg else "",
        "jiraKeys": sorted(set(re.findall(r"\bKAN-\d+\b", msg))),
    }


def cmd_merge(metrics_dir, out):
    reporte = _contexto()
    for path in sorted(glob.glob(os.path.join(metrics_dir, "**", "*.json"), recursive=True)):
        datos = _load(path, {}) or {}
        for clave, valor in datos.items():
            if isinstance(valor, dict) and isinstance(reporte.get(clave), dict):
                reporte[clave].update(valor)
            else:
                reporte[clave] = valor

    jobs = {k[len("RESULT_"):].lower(): v for k, v in os.environ.items() if k.startswith("RESULT_")}
    reporte["jobs"] = jobs
    tests = reporte.get("tests") or {}
    fallas_pruebas = tests.get("failed", 0) > 0
    otros_fallidos = [j for j, r in jobs.items() if r == "failure" and j != "pruebas"]
    # si el job de pruebas falló sin pruebas fallidas, fue el entorno (no compiló o no arrancó)
    pruebas_sin_fallas = jobs.get("pruebas") == "failure" and not fallas_pruebas
    if otros_fallidos or pruebas_sin_fallas:
        estado = "error"          # no compila, no arranca o fallo una herramienta
    elif fallas_pruebas:
        estado = "fallas"         # las pruebas encontraron fallas de Booksy
    else:
        estado = "ok"
    reporte["status"] = estado
    reporte["failedTests"] = (reporte.get("failedTests") or [])[:50]
    _save(out, reporte)
    _resumen(reporte)


def _resumen(r):
    destino = os.environ.get("GITHUB_STEP_SUMMARY")
    t = r.get("tests") or {}
    a = r.get("npmAudit") or {}
    e = r.get("eslint") or {}
    g = r.get("grep") or {}
    n = r.get("nugetVulnerable") or {}
    z = r.get("zap") or {}
    modo = "confirmación (filtro: `" + r.get("filter", "") + "`)" if r.get("mode") == "confirmacion" else "regresión (suite completa)"
    lineas = [
        f"## CI Booksy · estado: **{r['status']}**",
        "",
        f"Modo: **{modo}**",
        "",
        "| Grupo | Métrica | Valor |",
        "|---|---|---|",
        f"| Pruebas | Ejecutadas / pasan / fallan / omitidas | {t.get('total', 0)} / {t.get('passed', 0)} / {t.get('failed', 0)} / {t.get('skipped', 0)} |",
        f"| Pruebas | Aprobadas (de las ejecutadas) | {t.get('passRate') if t.get('passRate') is not None else 'n/d'} % |",
        f"| Pruebas | Cobertura de líneas | {t.get('lineCoverage') if t.get('lineCoverage') is not None else 'n/d'} % |",
        f"| npm audit | Críticas / altas / moderadas | {a.get('critical', 0)} / {a.get('high', 0)} / {a.get('moderate', 0)} |",
        f"| NuGet | Paquetes vulnerables | {n.get('packages', 0)} |",
        f"| ESLint | Errores / avisos / no-console / v-html | {e.get('errors', 0)} / {e.get('warnings', 0)} / {e.get('noConsole', 0)} / {e.get('vHtml', 0)} |",
    ]
    if z:
        lineas.append(f"| OWASP ZAP | Alertas altas / medias / bajas / info | {z.get('high', 0)} / {z.get('medium', 0)} / {z.get('low', 0)} / {z.get('info', 0)} |")
    for clave, valor in g.items():
        lineas.append(f"| grep | {clave} | {valor} |")
    por_nivel = t.get("byLevel") or {}
    if por_nivel:
        lineas += ["", "| Nivel | Total | Pasan | Fallan |", "|---|---|---|---|"]
        for nivel, f in por_nivel.items():
            lineas.append(f"| {nivel} | {f['total']} | {f['passed']} | {f['failed']} |")
    if z.get("alerts"):
        lineas += ["", "### OWASP ZAP (escaneo pasivo)", "", "| Riesgo | Objetivo | Alerta | Instancias |", "|---|---|---|---|"]
        for a in z["alerts"]:
            lineas.append(f"| {a['risk']} | {a['target']} | {a['name']} | {a['instances']} |")
    if r.get("failedTests"):
        lineas += ["", "### Fallas", "", "| Ítem | Nivel | Prueba |", "|---|---|---|"]
        for f in r["failedTests"]:
            lineas.append(f"| {f['item']} | {f['level']} | `{f['shortName']}` |")
    texto = "\n".join(lineas) + "\n"
    if destino:
        with open(destino, "a", encoding="utf-8") as fh:
            fh.write(texto)
    else:
        print(texto)


def cmd_notify(report_path):
    url = os.environ.get("JIRA_WEBHOOK_URL", "").strip()
    if not url:
        print("Sin JIRA_WEBHOOK_URL: no se envía nada a Jira.")
        return
    cuerpo = json.dumps(_load(report_path, {}), ensure_ascii=False).encode("utf-8")
    headers = {"Content-Type": "application/json"}
    token = os.environ.get("JIRA_WEBHOOK_TOKEN", "").strip()
    if token:
        headers["X-Automation-Webhook-Token"] = token
    req = urllib.request.Request(url, data=cuerpo, headers=headers, method="POST")
    with urllib.request.urlopen(req, timeout=30) as resp:
        print(f"Jira Automation respondió {resp.status}")


COMANDOS = {
    "kv": cmd_kv, "audit": cmd_audit, "eslint": cmd_eslint, "nuget": cmd_nuget,
    "trx": cmd_trx, "zap": cmd_zap, "merge": cmd_merge, "notify": cmd_notify,
}

if __name__ == "__main__":
    if len(sys.argv) < 2 or sys.argv[1] not in COMANDOS:
        sys.exit(__doc__)
    COMANDOS[sys.argv[1]](*sys.argv[2:])
