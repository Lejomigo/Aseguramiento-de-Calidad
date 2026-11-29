using System.Net;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Sistema;

/// <summary>
/// Pruebas de sistema (caja negra): se comportan como un cliente externo cualquiera,
/// sin sesión ni conocimiento del código, frente a Booksy completo en ejecución.
/// </summary>
public class AutorizacionTests
{
    [Fact]
    public async Task SEG_CO_01_D03_Borrar_una_cuenta_exige_autenticacion()
    {
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();
        try
        {
            (await BooksyApi.RegistrarComprador(http, correo)).EnsureSuccessStatusCode();

            // Sin token ni sesión: un tercero intenta borrar la cuenta de otra persona.
            var respuesta = await http.DeleteAsync($"/api/buyer/delete?email={Uri.EscapeDataString(correo)}");

            Assert.Contains(respuesta.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }

    [Fact]
    public async Task SEG_RS_05_CORS_rechaza_origenes_desconocidos()
    {
        using var http = BooksyApi.Cliente();
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, "/api/buyer/getByEmail?email=nadie@est.ucab.edu.ve");
        solicitud.Headers.Add("Origin", "https://sitio-malicioso.example");

        var respuesta = await http.SendAsync(solicitud);

        // Program.cs solo admite localhost: el navegador no debe recibir permiso para otro origen.
        Assert.False(respuesta.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
