using Booksy.Tests.Soporte;

namespace Booksy.Tests.Sistema;

/// <summary>
/// Integridad (caja negra): compras simultáneas del mismo libro (SEG-IN-05, D-14).
/// La suite corre en serie; aquí se lanzan a propósito dos solicitudes a la vez.
/// </summary>
public class ConcurrenciaTests
{
    [Fact]
    public async Task SEG_IN_05_D14_Un_libro_no_se_vende_dos_veces_con_compras_simultaneas()
    {
        using var http = BooksyApi.Cliente();
        var (libroId, _) = await Escenarios.LibroConVendedor(http);
        var a = await Escenarios.CompradorNuevo(http);
        var b = await Escenarios.CompradorNuevo(http);
        try
        {
            var respuestas = await Task.WhenAll(
                Escenarios.Comprar(http, a, libroId),
                Escenarios.Comprar(http, b, libroId));

            // ASVS V2.3.4: un recurso único no se vende dos veces.
            Assert.Equal(1, respuestas.Count(r => r.IsSuccessStatusCode));
            Assert.Single(await Escenarios.VentasDelLibro(http, libroId));
        }
        finally
        {
            foreach (var c in new[] { a, b })
                if ((await Escenarios.LibrosComprados(http, c)).Contains(libroId))
                    await Escenarios.AnularCompra(http, c, libroId);
            await Escenarios.BorrarLibro(http, libroId);
            await BooksyApi.BorrarComprador(http, a);
            await BooksyApi.BorrarComprador(http, b);
        }
    }
}
