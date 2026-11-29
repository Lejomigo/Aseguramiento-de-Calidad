# CI de Booksy UCAB (KAN-270)

## Archivos

```
.github/
  workflows/ci.yml        el workflow
  scripts/ci_metrics.py   convierte las salidas en métricas y avisa a Jira
project/                  código de Booksy (commit 2f24a03), sin bin/ ni obj/
tests/                    proyectos de prueba xUnit (se detectan solos)
```

El workflow espera el código en `project/backend` y `project/frontend`, igual que en freddybit/booksy-ucab. Si cambian las rutas, se editan las variables `env` al inicio de `ci.yml`.

## Jobs

| Job | Qué mide | Ítems de la tabla |
|---|---|---|
| Estático · backend | compila con .NET 9; NuGet vulnerables; grep de la inspección | SEG-CO-01, -05, -06, -08, SEG-RE-02, -04, SEG-RS-03, -05 |
| Estático · frontend | npm audit; ESLint (vue + security); grep; build | SEG-CO-02, -06, -08; IC-09, IC-15, IC-16 |
| Pruebas dinámicas | levanta el backend en `localhost:5000` y corre todo `tests/` con cobertura | según el nombre de cada prueba |
| Escaneo OWASP ZAP | escaneo **pasivo** (`zap-baseline`) del frontend y de la API en ejecución; no ataca ni modifica datos | cabeceras de seguridad, divulgación de información |
| Reporte y Jira | une las métricas, escribe el resumen del run y envía el JSON a Jira | — |

## Regresión y confirmación

- **Regresión:** cada push, la corrida diaria de las 6:00 de Caracas y cada ejecución manual sin filtro corren la suite completa.
- **Confirmación:** Actions → CI Booksy (Seguridad) → **Run workflow** → en `filtro` escribe los defectos o ítems corregidos, separados por coma (`D01`, `D07,SEG_CO_05`). Solo corren esas pruebas; el resumen del run indica el modo y el filtro. ZAP no corre en este modo.

Un run en rojo significa que Booksy no compila o que una prueba encontró una falla. Es evidencia, no un error del CI.

## Convención para las pruebas

El script saca el nivel y el ítem del nombre completo de cada prueba:

- **Nivel**, por el espacio de nombres: `Booksy.Tests.Unitarias`, `Booksy.Tests.Integracion`, `Booksy.Tests.Sistema`.
- **Ítem** de la tabla de especificaciones y **defecto** de la inspección, por el nombre del método: `SEG_CO_05_D01_La_contrasena_se_guarda_con_hash`.

Las pruebas de integración y de sistema llaman a la API en la URL de la variable `BOOKSY_API_URL`. El CI levanta el backend antes, y así no hay que modificar el código de Booksy.

El proyecto de pruebas necesita el paquete `coverlet.collector`, que la plantilla `dotnet new xunit` ya trae, para medir la cobertura.

## Conexión con Jira

1. En Jira: **Configuración del proyecto → Automatización → Crear regla**. Disparador: **Webhook entrante**. Copia la URL y el secreto.
2. En GitHub: **Settings → Secrets and variables → Actions**. Crea `JIRA_WEBHOOK_URL` y, si Jira te dio un secreto, `JIRA_WEBHOOK_TOKEN`.
3. Arma la regla así:
   - **Rama avanzada** «Para cada» sobre `{{webhookData.failedTests}}`, con la variable `falla`.
   - Dentro de la rama: **Buscar incidencias** con `project = KAN AND labels = {{falla.key}} AND statusCategory != Done`.
   - **Condición**: `{{lookupIssues.size}}` igual a `0`. Esto evita crear tickets repetidos en cada push.
   - **Crear incidencia** (Error o Tarea):
     - Resumen: `[{{falla.item}}] Falla {{falla.level}}: {{falla.shortName}}`.
     - Descripción: `{{falla.message}}`, `Defecto: {{falla.defect}}` y `Run: {{webhookData.runUrl}}`.
     - Campos adicionales: `{"fields":{"labels":["proyecto-final","dinamica","{{falla.level}}","{{falla.item}}","{{falla.key}}","ci-auto"]}}`.

Las etiquetas siguen la guía del equipo: fase, técnica (`unitarias`, `integracion` o `sistema`) e ítem de la tabla. Por eso el dashboard de Santiago se actualiza solo cuando aparece una falla.

El JSON también trae `status`, `tests`, `npmAudit`, `eslint`, `grep`, `nugetVulnerable`, `jiraKeys` y `runUrl`. Una segunda rama de la misma regla puede comentar esos totales en una tarea fija, por ejemplo «Estado del CI». Cada run también deja el archivo `ci-report.json` como artefacto.

Para enlazar los commits con Jira, instala la app **GitHub for Jira** y empieza cada mensaje de commit con la clave: `KAN-264: pruebas de login`.
