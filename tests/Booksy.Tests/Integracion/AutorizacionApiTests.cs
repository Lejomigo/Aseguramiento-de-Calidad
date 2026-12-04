using System.Net;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Integracion;

/// <summary>
/// Confidencialidad (caja gris): control de acceso a los datos de cada comprador
/// en los endpoints de la API (SEG-CO-01, SEG-CO-04).
/// </summary>
public class AutorizacionApiTests
{
    private static readonly HttpStatusCode[] Rechazos = { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden };

    [Fact]
    public async Task SEG_CO_01_D03_Consultar_las_compras_de_otro_comprador_exige_autorizacion()
    {
        using var http = BooksyApi.Cliente();
        var a = await Escenarios.CompradorNuevo(http);
        var b = await Escenarios.CompradorNuevo(http);
        try
        {
            // A inicia sesión; Booksy no emite token, así que la solicitud no lleva credenciales de B.
            await BooksyApi.IniciarSesion(http, a, BooksyApi.ClaveDePrueba);
            var respuesta = await http.GetAsync($"/api/buyer/purchases?email={Uri.EscapeDataString(b)}");

            // ASVS V8.2.2: solo el dueño ve su historial de compras.
            Assert.Contains(respuesta.StatusCode, Rechazos);
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, a);
            await BooksyApi.BorrarComprador(http, b);
        }
    }

    [Fact]
    public async Task SEG_CO_04_El_correo_no_viaja_en_la_URL()
    {
        using var http = BooksyApi.Cliente();
        var correo = await Escenarios.CompradorNuevo(http);
        try
        {
            var q = Uri.EscapeDataString(correo);
            var porUrl = new[]
            {
                await http.GetAsync($"/api/buyer/getByEmail?email={q}"),
                await http.GetAsync($"/api/buyer/purchases?email={q}"),
            };

            // ASVS V14.2.1: un dato personal en la query string queda en logs, historial y proxies.
            Assert.All(porUrl, r => Assert.False(r.IsSuccessStatusCode,
                $"{r.RequestMessage!.RequestUri!.AbsolutePath} aceptó el correo en la URL ({(int)r.StatusCode})."));
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }
}
