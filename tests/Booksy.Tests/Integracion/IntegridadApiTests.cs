using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Integracion;

/// <summary>
/// Integridad y resistencia (caja gris): quién puede modificar libros y compras, y si una
/// compra se completa entera o no deja rastro, y si el registro de vendedor admite correos duplicados
/// (SEG-IN-01, SEG-IN-02, SEG-IN-03, SEG-IN-04, SEG-RS-04).
/// </summary>
public class IntegridadApiTests
{
    private static readonly HttpStatusCode[] Rechazos = { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden };

    [Fact]
    public async Task SEG_IN_01_D04_No_se_puede_anular_la_compra_de_otro_comprador()
    {
        using var http = BooksyApi.Cliente();
        var (libroId, _) = await Escenarios.LibroConVendedor(http);
        var a = await Escenarios.CompradorNuevo(http);
        var b = await Escenarios.CompradorNuevo(http);
        try
        {
            (await Escenarios.Comprar(http, a, libroId)).EnsureSuccessStatusCode();

            // B inicia sesión y pide anular la compra de A.
            await BooksyApi.IniciarSesion(http, b, BooksyApi.ClaveDePrueba);
            var respuesta = await Escenarios.AnularCompra(http, a, libroId);

            Assert.Contains(respuesta.StatusCode, Rechazos);
            Assert.Contains(libroId, await Escenarios.LibrosComprados(http, a));
        }
        finally
        {
            if ((await Escenarios.LibrosComprados(http, a)).Contains(libroId))
                await Escenarios.AnularCompra(http, a, libroId);
            await Escenarios.BorrarLibro(http, libroId);
            await BooksyApi.BorrarComprador(http, a);
            await BooksyApi.BorrarComprador(http, b);
        }
    }

    [Fact]
    public async Task SEG_IN_01_D03_Editar_un_libro_ajeno_es_rechazado()
    {
        using var http = BooksyApi.Cliente();
        var (libroId, correoVendedor) = await Escenarios.LibroConVendedor(http, costo: 12.5f);
        try
        {
            // Sin sesión: un tercero cambia el precio del libro.
            var editado = Escenarios.Libro(libroId, Escenarios.Vendedor(correoVendedor, Escenarios.IdUnico()), costo: 0.01f);
            var respuesta = await http.PostAsJsonAsync("/api/Books/Edit", editado);

            using var doc = JsonDocument.Parse(await http.GetStringAsync($"/api/Books/{libroId}"));
            var costo = Escenarios.Prop(doc.RootElement, "_cost")!.Value.GetSingle();

            Assert.Contains(respuesta.StatusCode, Rechazos);
            Assert.Equal(12.5f, costo);
        }
        finally
        {
            await Escenarios.BorrarLibro(http, libroId);
        }
    }

    [Fact]
    public async Task SEG_IN_02_El_cliente_no_puede_fijar_el_vendedor_de_un_libro()
    {
        using var http = BooksyApi.Cliente();
        var libroId = Escenarios.IdUnico();
        const string Victima = "vendedor.real@est.ucab.edu.ve";
        try
        {
            // Asignación masiva: el cuerpo trae el vendedor que quiere quien llama.
            var libro = Escenarios.Libro(libroId, Escenarios.Vendedor(Victima, Escenarios.IdUnico()));
            var respuesta = await Escenarios.PublicarLibro(http, libro);

            if (respuesta.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await http.GetStringAsync($"/api/Books/{libroId}"));
                var vendedor = Escenarios.Prop(Escenarios.Prop(doc.RootElement, "_seller")!.Value, "_email")!.Value.GetString();
                // ASVS V15.3.3: el servidor no debe aceptar el vendedor que manda el cliente.
                Assert.NotEqual(Victima, vendedor);
            }
        }
        finally
        {
            await Escenarios.BorrarLibro(http, libroId);
        }
    }

    [Fact]
    public async Task SEG_IN_04_D14_Una_compra_incompleta_se_revierte()
    {
        using var http = BooksyApi.Cliente();
        // Libro publicado cuyo vendedor no lo tiene en su catálogo: confirm-purchase no lo encuentra.
        var libroId = Escenarios.IdUnico();
        (await Escenarios.PublicarLibro(http,
            Escenarios.Libro(libroId, Escenarios.Vendedor(BooksyApi.CorreoDePrueba(), Escenarios.IdUnico())))).EnsureSuccessStatusCode();
        var comprador = await Escenarios.CompradorNuevo(http);
        try
        {
            await Escenarios.Comprar(http, comprador, libroId);

            var comprado = (await Escenarios.LibrosComprados(http, comprador)).Contains(libroId);
            var enCatalogo = await Escenarios.LibroEnCatalogo(http, libroId);
            var hayVenta = (await Escenarios.VentasDelLibro(http, libroId)).Count > 0;

            // ASVS V2.3.3: o se completan compra, retiro del catálogo y venta, o no se hace ninguno.
            var completa = comprado && !enCatalogo && hayVenta;
            var revertida = !comprado && enCatalogo && !hayVenta;
            Assert.True(completa || revertida,
                $"Estado parcial: comprado={comprado}, en catálogo={enCatalogo}, venta={hayVenta}.");
        }
        finally
        {
            await Escenarios.BorrarLibro(http, libroId);
            await BooksyApi.BorrarComprador(http, comprador);
        }
    }

    [Fact]
    public async Task SEG_RS_04_Una_compra_con_un_libro_inexistente_no_modifica_al_comprador()
    {
        using var http = BooksyApi.Cliente();
        var comprador = await Escenarios.CompradorNuevo(http);
        try
        {
            var respuesta = await Escenarios.Comprar(http, comprador, 999_999_999);

            // ASVS V16.5.3: si un paso falla, la transacción no se procesa.
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            Assert.Empty(await Escenarios.LibrosComprados(http, comprador));
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, comprador);
        }
    }

    [Fact]
    public async Task SEG_IN_03_El_registro_de_vendedor_rechaza_un_correo_ya_registrado()
    {
        // CP-39. SellerService.RegisterSeller busca el duplicado con ExistsSeller("_email", ...), pero la
        // propiedad de C# se llama Email: la reflexión no la encuentra y el duplicado pasa (mismo error que CP-07).
        // Booksy no tiene endpoint para borrar vendedores; en el CI cada run empieza con datos limpios.
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();

        (await Escenarios.RegistrarVendedor(http, Escenarios.Vendedor(correo, Escenarios.IdUnico()))).EnsureSuccessStatusCode();

        var segundo = await Escenarios.RegistrarVendedor(http, Escenarios.Vendedor(correo, Escenarios.IdUnico()));

        Assert.Equal(HttpStatusCode.BadRequest, segundo.StatusCode);
    }
}
