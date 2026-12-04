using Booksy.Tests.Soporte;

namespace Booksy.Tests.Integracion;

/// <summary>
/// Responsabilidad (caja gris): se revisa el registro (log) que escribe el backend mientras
/// atiende las peticiones. El CI guarda esa salida en server.log y pasa su ruta en
/// BOOKSY_SERVER_LOG; sin esa variable, las pruebas se omiten.
/// </summary>
public class ResponsabilidadTests
{
    private static readonly string? RutaLog = Environment.GetEnvironmentVariable("BOOKSY_SERVER_LOG");

    private static async Task<string> LeerLog()
    {
        await Task.Delay(500); // dar tiempo a que el backend escriba
        using var fs = new FileStream(RutaLog!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var lector = new StreamReader(fs);
        return await lector.ReadToEndAsync();
    }

    [SkippableFact]
    public async Task SEG_RE_01_D15_Un_inicio_de_sesion_fallido_queda_registrado()
    {
        Skip.If(string.IsNullOrEmpty(RutaLog) || !File.Exists(RutaLog), "Falta BOOKSY_SERVER_LOG (lo define el CI).");
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();

        await BooksyApi.IniciarSesion(http, correo, "clave-equivocada");

        // ASVS V16.3.1: el intento fallido debe quedar registrado con quién lo intentó.
        Assert.Contains(correo, await LeerLog());
    }

    [SkippableFact]
    public async Task SEG_RE_04_El_registro_no_incluye_contrasenas()
    {
        Skip.If(string.IsNullOrEmpty(RutaLog) || !File.Exists(RutaLog), "Falta BOOKSY_SERVER_LOG (lo define el CI).");
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();
        try
        {
            await BooksyApi.RegistrarComprador(http, correo);
            await BooksyApi.IniciarSesion(http, correo, BooksyApi.ClaveDePrueba);

            // ASVS V16.2.5: los registros no deben contener credenciales.
            Assert.DoesNotContain(BooksyApi.ClaveDePrueba, await LeerLog());
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }

    // Una fecha y hora en la línea del log (2026-12-03 19:40, 03/12/2026 19:40:05, etc.).
    private static readonly System.Text.RegularExpressions.Regex FechaHora =
        new(@"\d{1,4}[-/]\d{1,2}[-/]\d{1,4}[ T]\d{1,2}:\d{2}");

    [SkippableFact]
    public async Task SEG_RE_02_D15_El_registro_incluye_cuando_quien_y_que()
    {
        Skip.If(string.IsNullOrEmpty(RutaLog) || !File.Exists(RutaLog), "Falta BOOKSY_SERVER_LOG (lo define el CI).");
        using var http = BooksyApi.Cliente();
        var (libroId, _) = await Escenarios.LibroConVendedor(http);
        var comprador = await Escenarios.CompradorNuevo(http);
        try
        {
            await Escenarios.Comprar(http, comprador, libroId);

            // ASVS V16.2.1: cada entrada dice cuándo, quién y qué. Se busca una línea con las tres cosas.
            var lineas = (await LeerLog()).Split('\n');
            Assert.Contains(lineas, l =>
                l.Contains(comprador, StringComparison.OrdinalIgnoreCase) &&
                l.Contains("compra", StringComparison.OrdinalIgnoreCase) &&
                FechaHora.IsMatch(l));
        }
        finally
        {
            await Escenarios.AnularCompra(http, comprador, libroId);
            await Escenarios.BorrarLibro(http, libroId);
            await BooksyApi.BorrarComprador(http, comprador);
        }
    }

    [SkippableFact]
    public async Task SEG_RE_03_D15_Un_acceso_no_autorizado_queda_registrado()
    {
        Skip.If(string.IsNullOrEmpty(RutaLog) || !File.Exists(RutaLog), "Falta BOOKSY_SERVER_LOG (lo define el CI).");
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();

        // Sin sesión: intento de borrar una cuenta (aquí, una que no existe).
        await http.DeleteAsync($"/api/buyer/delete?email={Uri.EscapeDataString(correo)}");

        // ASVS V16.3.2: los intentos de autorización fallidos quedan registrados con el recurso.
        var lineas = (await LeerLog()).Split('\n');
        // Se busca la parte única del correo (antes de la @), que no cambia si el log la codifica en la URL.
        var unico = correo.Split('@')[0];
        Assert.Contains(lineas, l => l.Contains(unico, StringComparison.OrdinalIgnoreCase) && l.Contains("/api/buyer/delete"));
    }
}
