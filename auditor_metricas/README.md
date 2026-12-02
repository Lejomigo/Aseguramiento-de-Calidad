# A5 auditor-métricas (KAN-274)

Pieza A5 de la arquitectura agéntica: **lee Jira, calcula con Python (sin IA) y deja el corte de métricas.** Se puede volver a correr con los mismos datos y da el mismo resultado.

```
Jira (KAN)  ──►  auditor_metricas.py  ──►  corte_metricas_<fecha>.csv / .json / .md / .html
ci-report.json ─┘          │
(último CI)                └──►  comentario con la tabla en el ticket "Corte de métricas"
```

## De dónde sale cada métrica

| Métrica | Cómo se calcula | Fuente |
|---|---|---|
| M-01, M-03, M-04 | Se recalculan solo si se pasa `--matrices` con el CSV de las matrices; si no, se informa la línea base | Los ✓ de las matrices no están en Jira |
| M-02 | Distribución por Criterio, Severidad y Matriz (entrega 1) y por Subcaracterística (inspección y fallas del CI); marca los grupos de más del 30 % | Jira: subtareas de KAN-36, de KAN-258 y `ci-auto` |
| M-05 | Línea base (90,6 %) | Necesita las copias individuales; no está en Jira |
| M-06 | Hallazgos ÷ horas registradas, por etiqueta de técnica | Jira: horas y etiquetas |
| M-07 | Cerradas a tiempo ÷ vencidas a la fecha de corte | Jira: vencimiento y resolución |
| M-08, M-09, M-11, M-13 | Valor documentado | Informes de inspección y walkthrough |
| M-10 | Defectos de severidad 4 o 5 ÷ total (12 de 20) | `datos/defectos_inspeccion.json` |
| M-12 | Fallas sin defecto de la inspección ÷ (20 + nuevas) | ci-report o etiqueta `hallazgo-nuevo` |
| M-14a | Casos ejecutados ÷ planificados | Casos de A2 en Jira; si no hay, la suite del CI |
| M-14b | Defectos mayores (D-01 a D-12) con al menos una prueba o caso ÷ 12 | ci-report + Jira |
| M-15 | Defectos de la inspección que fallan al ejecutar ÷ defectos probados | ci-report |
| M-16, M-21 | Pendientes: necesitan el inventario de endpoints o la matriz con archivo y línea | — |
| M-17, M-18 | Desde el CSV de AUD-01 (`--aud01`) cuando se ejecute la auditoría | AUD-01 |
| M-19 | Fallas `ci-auto` cerradas ÷ total, con las mayores aparte | Jira |
| M-20 | Responsables con horas ÷ responsables asignados | Jira |
| IA-RECHAZO | Rechazado ÷ (Aceptado + Corregido + Rechazado), en total y por agente (`agente-a1`, `agente-a2`, …) | Jira: campo Revision IA (sin `ci-auto`) |
| COB-34 | Ítems seleccionados con al menos una prueba o caso ÷ 34 | ci-report + Jira |
| IND-* | Por indicador: ítems asociados cuyas pruebas pasan todas ÷ ítems asociados con prueba | ci-report + `datos/indicadores.json` |

## Decisiones para revisar (Santiago)

1. **IND-\*:** la tabla KAN-256 define A y B en términos de datos o mecanismos. Aquí se aproximan **por ítem**: un ítem cuenta como conforme si todas sus pruebas pasan. Si prefieres otra operacionalización, se cambia en `calcular()`.
2. **M-14a:** un caso de A2 cuenta como "ejecutado" cuando su ticket está cerrado. Si el equipo usa otro estado, hay que ajustarlo.
3. **M-06:** depende de que cada tarea tenga la etiqueta de su técnica (`inspeccion`, `walkthrough`, `unitarias`, `integracion`, `sistema`) y horas registradas.
4. **Umbrales:** están en `config.json`, copiados del plan. El de la tasa de rechazo está vacío hasta que lo defina el profesor.
5. **Ticket del corte:** crea en Jira el ticket "Corte de métricas" y pon su clave en la variable `TICKET_CORTE` de GitHub, o en `ticket_corte` de `config.json`.

## Cómo correrlo

**En GitHub (automático):** workflow **"A5 auditor-métricas (Jira → Python → corte)"**. Corre al terminar cada CI, los lunes y a mano. El corte queda en el artefacto `corte-metricas`.

**En tu máquina (PowerShell):**
```
pip install jinja2
$env:JIRA_EMAIL="tu-correo"; $env:JIRA_API_TOKEN="tu-token"
python auditor_metricas/auditor_metricas.py --ci ruta\a\ci-report.json
```
Opciones: `--matrices archivo.csv` (columnas `matriz,artefacto,criterio,especificacion,resultado,palabras`), `--aud01 archivo.csv` (columnas `criterio,resultado` con C, NC-M, NC-m, OBS o NA), `--comentar KAN-xxx`, `--fecha AAAA-MM-DD`.

## Archivos

| Archivo | Para qué |
|---|---|
| `auditor_metricas.py` | Lectura de Jira, cálculo y salidas |
| `config.json` | Proyecto, tickets padre, nombres de campos, técnicas, umbrales y líneas base |
| `plantillas/corte_metricas.md.j2`, `.html.j2` | Plantillas Jinja2 del corte (base para A6 generar-informe) |
| `../datos/` | Catálogo de los 36 ítems, indicadores IND-* y defectos de INS-C01 |
| `../herramientas/jira_client.py` | Cliente de la API de Jira |
