using System.Text.Json;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Sistema;

/// <summary>Autenticidad (caja negra): segundo factor en el inicio de sesión (SEG-AU-04).</summary>
public class AutenticacionSistemaTests
{
    [Fact]
    public async Task SEG_AU_04_El_inicio_de_sesion_pide_un_segundo_factor()
    {
        using var http = BooksyApi.Cliente();
        var correo = await Escenarios.CompradorNuevo(http);
        try
        {
            var respuesta = await BooksyApi.IniciarSesion(http, correo, BooksyApi.ClaveDePrueba);
            using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

            // ASVS V6.3.3: con solo la contraseña no se entrega la sesión ni los datos del perfil.
            var accesoDirecto = Escenarios.Prop(doc.RootElement, "success")?.ValueKind == JsonValueKind.True
                                && Escenarios.Prop(doc.RootElement, "buyer") is not null;
            Assert.False(accesoDirecto, "El inicio de sesión dio acceso con un solo factor.");
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }
}
