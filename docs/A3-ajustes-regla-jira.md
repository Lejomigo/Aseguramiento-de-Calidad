# A3: ajustes de la regla "CI Booksy → fallas a Jira (KAN-270)"

El CI ya manda en cada falla del webhook estos datos nuevos:

| Valor inteligente | Ejemplo | Para qué |
|---|---|---|
| `{{falla.subcaracteristica}}` | `Confidencialidad` | Llenar el campo **Subcaracterística** |
| `{{falla.defectLabel}}` | `D-08` o `hallazgo-nuevo` | Etiqueta del defecto (la usa A5 para M-12, M-14 y M-19) |
| `{{falla.defectText}}` | `D-08` o `ninguno (hallazgo nuevo de la fase dinámica)` | Texto de la descripción, nunca vacío |
| `{{webhookData.tests.passed}}` / `{{webhookData.tests.total}}` / `{{webhookData.tests.passRate}}` | `3` / `13` / `23.1` | Total de pruebas aprobadas |

## Cambios en el paso "Crear actividad"

1. **Elemento principal:** `KAN-267`.
2. **Persona asignada:** Diego.
3. **Subcaracterística:** en "Elegir campos para establecer" agrega el campo y escribe `{{falla.subcaracteristica}}`. Los valores coinciden con las opciones del desplegable: Confidencialidad, Integridad, No Repudio, Responsabilidad, Autenticidad y Resistencia.
4. **Descripción:** cambia la línea del defecto por `Defecto de la inspección: {{falla.defectText}}`.
5. **Campos adicionales (etiquetas):**
   ```
   {"fields":{"labels":["proyecto-final","dinamica","{{falla.level}}","{{falla.item}}","{{falla.defectLabel}}","{{falla.key}}","ci-auto"]}}
   ```

## Los 10 tickets que ya existen (KAN-283 a KAN-292)

Agrégales a mano la etiqueta del defecto. Con edición en bloque es rápido:

| Ítem de la falla | Etiqueta |
|---|---|
| SEG-CO-05 | D-01 |
| SEG-CO-03 (las dos) | D-02 |
| SEG-CO-01, SEG-NR-01, SEG-NR-02 | D-03 |
| SEG-RS-03 | D-07 |
| SEG-AU-08 | D-08 |
| SEG-RE-01 | D-15 |
| SEG-IN-03 (KAN-289) | hallazgo-nuevo |

## Decisiones

- **OWASP ZAP no crea tickets:** sus alertas son de un escaneo pasivo y no se asocian a un ítem SEG. Su reporte queda en el artefacto `zap-reportes` de cada run.
- **No duplica:** comprobado el 29/11 (ejecución de las 19:19, sin "Crear actividad").
- **KAN-289 sin defecto:** es la falla de SEG-IN-03, un hallazgo nuevo de la fase dinámica que no salió en la inspección. Desde ahora su descripción lo dice explícitamente.
