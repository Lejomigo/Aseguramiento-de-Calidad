# Pruebas dinámicas de seguridad: Booksy UCAB

Proyecto xUnit en `Booksy.Tests/`. Cada prueba afirma el comportamiento **seguro** que pide la tabla de especificaciones (KAN-256). Si una prueba falla, la falla confirma el defecto de la inspección (D-xx) que lleva en el nombre. Las que pasan muestran controles que Booksy sí cumple.

## Convención (la usa el CI para etiquetar en Jira)

| Parte del nombre | Ejemplo | Para qué sirve |
|---|---|---|
| Espacio de nombres | `Booksy.Tests.Unitarias`, `.Integracion`, `.Sistema` | Nivel de prueba |
| Inicio del método | `SEG_CO_05` | Ítem de la tabla de especificaciones |
| Defecto, si lo hay | `D01` | Defecto de la inspección INS-C01 |

Ejemplo: `Booksy.Tests.Unitarias.ProfileTests.SEG_CO_05_D01_La_contrasena_no_se_guarda_en_texto_plano`.

## Casos iniciales

| Nivel y enfoque | Prueba | Ítem | Defecto | Resultado esperado hoy |
|---|---|---|---|---|
| Unitaria, caja blanca | La contraseña no se guarda en texto plano | SEG-CO-05 | D-01 | Falla |
| Unitaria, caja blanca | El perfil serializado no incluye la contraseña | SEG-CO-03 | D-02 | Falla |
| Unitaria, caja blanca | Cambiar la contraseña exige la actual | SEG-AU-07 | — | Pasa |
| Integración, caja gris | El inicio de sesión no devuelve la contraseña | SEG-CO-03 | D-02 | Falla |
| Integración, caja gris | Un error no devuelve la traza de la pila | SEG-RS-03 | D-07 | Falla |
| Integración, caja gris | El inicio de sesión no revela si el correo existe | SEG-AU-08 | D-08 | Falla |
| Integración, caja gris | El registro rechaza un correo ya registrado | SEG-IN-03 | nuevo | Falla* |
| Sistema, caja negra | Borrar una cuenta exige autenticación | SEG-CO-01 | D-03 | Falla |
| Sistema, caja negra | CORS rechaza orígenes desconocidos | SEG-RS-05 | — | Pasa |
| Sistema, caja negra | Una venta no se puede registrar sin autenticación | SEG-NR-01 | D-03 | Falla |
| Sistema, caja negra | Un registro de venta no se puede borrar sin autenticación | SEG-NR-02 | D-03 | Falla |
| Integración, caja gris | Un inicio de sesión fallido queda registrado en el log | SEG-RE-01 | D-15 | Falla en el CI; omitida en local |
| Integración, caja gris | El log no incluye contraseñas | SEG-RE-04 | — | Pasa en el CI; omitida en local |

Las seis subcaracterísticas de Seguridad (ISO/IEC 25010:2023) tienen al menos un caso:

| Subcaracterística | Ítems probados |
|---|---|
| Confidencialidad | SEG-CO-01, SEG-CO-03, SEG-CO-05 |
| Integridad | SEG-IN-03 |
| No repudio | SEG-NR-01, SEG-NR-02 |
| Responsabilidad | SEG-RE-01, SEG-RE-04 |
| Autenticidad | SEG-AU-07, SEG-AU-08 |
| Resistencia | SEG-RS-03, SEG-RS-05 |

Las pruebas de responsabilidad leen el log del backend (`server.log`), cuya ruta el CI pasa en `BOOKSY_SERVER_LOG`. En local se omiten, salvo que levantes el backend con su salida a un archivo y definas esa variable.

\* Posible hallazgo nuevo, a confirmar con el CI. `RegisterBuyer` busca duplicados con `ExistsBuyer("_email", ...)`, pero la propiedad de C# se llama `Email`: la reflexión no la encuentra y el duplicado pasa. En el walkthrough (W-08) el autor dijo lo contrario.

## Regresión y confirmación en el CI

- **Regresión:** cada push, la corrida diaria de las 6:00 y cada ejecución manual sin filtro corren la suite completa. Si un cambio rompe algo que antes pasaba, se ve en ese run.
- **Confirmación:** cuando el Equipo 14 corrija un defecto, ve a Actions → CI Booksy (Seguridad) → **Run workflow** y escribe en `filtro` el defecto o el ítem, por ejemplo `D01` o `D07,SEG_CO_05`. Solo corren esas pruebas, y si el defecto quedó corregido pasan de rojo a verde.

En local, lo mismo se hace con `dotnet test tests/Booksy.Tests --filter "FullyQualifiedName~D01"`.

## Cómo correrlas en tu máquina

```
# Terminal 1: levantar Booksy
cd project/backend
dotnet run

# Terminal 2: correr las pruebas
dotnet test tests/Booksy.Tests
```

Las pruebas unitarias no necesitan el backend levantado. Las de integración y de sistema sí. La URL por defecto es `http://localhost:5000`; se cambia con la variable `BOOKSY_API_URL`.

Las pruebas que registran usuarios borran sus cuentas al terminar. Aun así, Booksy reescribe `buyers.json` completo al guardar, así que en local el archivo puede quedar con otro formato. Para devolverlo a su estado original:

```
git checkout -- project/backend/models/data
```

En el CI no hace falta: cada run empieza con una copia limpia.
