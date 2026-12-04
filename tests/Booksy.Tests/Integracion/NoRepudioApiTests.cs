using Booksy.Tests.Soporte;

namespace Booksy.Tests.Integracion;

/// <summary>No repudio (caja gris): una compra deja prueba de que ocurrió (SEG-NR-01).</summary>
public class NoRepudioApiTests
{
    [Fact]
    public async Task SEG_NR_01_Una_compra_deja_registro_completo_de_la_venta()
    {
        using var http = BooksyApi.Cliente();
        var (libroId, correoVendedor) = await Escenarios.LibroConVendedor(http, costo: 25f);
        var comprador = await Escenarios.CompradorNuevo(http);
        var antes = DateTime.Now.AddMinutes(-1);
        try
        {
            (await Escenarios.Comprar(http, comprador, libroId)).EnsureSuccessStatusCode();

            var venta = Assert.Single(await Escenarios.VentasDelLibro(http, libroId));
            Assert.Equal(comprador, Escenarios.Prop(venta, "buyerEmail")?.GetString(), ignoreCase: true);
            Assert.Equal(correoVendedor, Escenarios.Prop(venta, "sellerEmail")?.GetString(), ignoreCase: true);
            Assert.Equal(25d, Escenarios.Prop(venta, "montoTotal")!.Value.GetDouble(), precision: 2);
            Assert.True(Escenarios.Prop(venta, "fechaDeVenta")!.Value.GetDateTime() >= antes);
        }
        finally
        {
            await Escenarios.AnularCompra(http, comprador, libroId);
            await Escenarios.BorrarLibro(http, libroId);
            await BooksyApi.BorrarComprador(http, comprador);
        }
    }
}
