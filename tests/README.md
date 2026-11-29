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

\* Posible hallazgo nuevo, a confirmar con el CI. `RegisterBuyer` busca duplicados con `ExistsBuyer("_email", ...)`, pero la propiedad de C# se llama `Email`: la reflexión no la encuentra y el duplicado pasa. En el walkthrough (W-08) el autor dijo lo contrario.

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
