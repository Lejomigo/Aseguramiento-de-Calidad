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
}
