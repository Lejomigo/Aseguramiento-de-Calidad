# Aseguramiento de la Calidad del Software: Booksy UCAB (Equipo 16)

Repositorio del proyecto final de aseguramiento de la calidad sobre Booksy UCAB.

- `project/`: código de Booksy (backend ASP.NET Core .NET 9 y frontend Vue 3), tomado de
  [freddybit/booksy-ucab](https://github.com/freddybit/booksy-ucab) en el commit `2f24a03`
  (13/01/2026), sin las carpetas `bin/`, `obj/` ni la configuración del IDE. Es el mismo
  commit que revisaron la inspección INS-C01 y el walkthrough WT-01.
- `tests/`: pruebas unitarias, de integración y de sistema del Equipo 16.
- `.github/`: CI con GitHub Actions (KAN-270). Ver [.github/CI.md](.github/CI.md).

Cada commit lleva la clave de Jira, por ejemplo `KAN-264: pruebas de login`.
