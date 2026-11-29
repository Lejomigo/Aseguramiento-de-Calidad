using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Sistema;

/// <summary>
/// No repudio (caja negra): un registro de venta solo sirve como prueba de que la venta
/// ocurrió si nadie ajeno puede fabricarlo ni borrarlo. Las ventas de estas pruebas son
/// inventadas por la prueba y se borran al terminar.
/// </summary>
public class NoRepudioTests
{
    private static async Task<int> PrimerLibroId(HttpClient http)
    {
        using var doc = JsonDocument.Parse(await http.GetStringAsync("/api/Books"));
        return doc.RootElement.EnumerateArray().First().GetProperty("_id").GetInt32();
    }

    private static async Task<HttpResponseMessage> FabricarVenta(HttpClient http, int libroId) =>
        await http.PostAsJsonAsync("/api/ventas", new
        {
            libroId,
            vendedorId = 1,
            compradorId = 1,
            sellerEmail = "vendedor.inventado@est.ucab.edu.ve",
            buyerEmail = BooksyApi.CorreoDePrueba(),
            cost = 1,
        });

    private static async Task<int?> CodigoDeVenta(HttpResponseMessage respuesta)
    {
        if (!respuesta.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("codigoDeCompra", out var c) ? c.GetInt32() : null;
    }

    [Fact]
    public async Task SEG_NR_01_D03_Una_venta_no_se_puede_registrar_sin_autenticacion()
    {
        using var http = BooksyApi.Cliente();
        int? codigo = null;
        try
        {
            // Sin sesión: un tercero inventa una venta entre dos personas.
            var respuesta = await FabricarVenta(http, await PrimerLibroId(http));
            codigo = await CodigoDeVenta(respuesta);

            Assert.Contains(respuesta.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        }
        finally
        {
            if (codigo is not null) await http.DeleteAsync($"/api/ventas/{codigo}/hard");
        }
    }

    [SkippableFact]
    public async Task SEG_NR_02_D03_Un_registro_de_venta_no_se_puede_borrar_sin_autenticacion()
    {
        using var http = BooksyApi.Cliente();
        var codigo = await CodigoDeVenta(await FabricarVenta(http, await PrimerLibroId(http)));
        Skip.If(codigo is null, "No se pudo crear la venta de prueba: revisar SEG_NR_01.");

        // Sin sesión: un tercero intenta borrar definitivamente el registro de la venta.
        var respuesta = await http.DeleteAsync($"/api/ventas/{codigo}/hard");
        if (respuesta.IsSuccessStatusCode) codigo = null; // ya quedó borrada

        try
        {
            Assert.Contains(respuesta.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        }
        finally
        {
            if (codigo is not null) await http.DeleteAsync($"/api/ventas/{codigo}/hard");
        }
    }
}
