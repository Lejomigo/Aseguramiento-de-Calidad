using System.Net;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Integracion;

/// <summary>
/// Pruebas de integración (caja gris) de la API de compradores: controlador, servicio,
/// repositorio y archivos JSON trabajando juntos, contra el backend en ejecución.
/// </summary>
public class BuyerApiTests
{
    [Fact]
    public async Task SEG_CO_03_D02_El_inicio_de_sesion_no_devuelve_la_contrasena()
    {
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();
        try
        {
            (await BooksyApi.RegistrarComprador(http, correo)).EnsureSuccessStatusCode();

            var respuesta = await BooksyApi.IniciarSesion(http, correo, BooksyApi.ClaveDePrueba);
            var cuerpo = await respuesta.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            Assert.DoesNotContain(BooksyApi.ClaveDePrueba, cuerpo);
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }

    [Fact]
    public async Task SEG_RS_03_D07_Un_error_no_devuelve_la_traza_de_la_pila()
    {
        using var http = BooksyApi.Cliente();

        // Correo inexistente: hace que BuyerService lance una excepción.
        var respuesta = await BooksyApi.IniciarSesion(http, BooksyApi.CorreoDePrueba(), "x");
        var cuerpo = await respuesta.Content.ReadAsStringAsync();

        // ASVS V16.5.1: mensaje genérico, sin traza ni detalles internos.
        Assert.DoesNotContain("\"stack\"", cuerpo);
        Assert.DoesNotContain("backend.", cuerpo);
    }

    [Fact]
    public async Task SEG_AU_08_D08_El_inicio_de_sesion_no_revela_si_el_correo_existe()
    {
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();
        try
        {
            (await BooksyApi.RegistrarComprador(http, correo)).EnsureSuccessStatusCode();

            var claveMala = await BooksyApi.IniciarSesion(http, correo, "clave-equivocada");
            var correoInexistente = await BooksyApi.IniciarSesion(http, BooksyApi.CorreoDePrueba(), "clave-equivocada");

            // Las dos respuestas deben ser indistinguibles para quien ataca.
            Assert.Equal(claveMala.StatusCode, correoInexistente.StatusCode);
            Assert.Equal(
                await claveMala.Content.ReadAsStringAsync(),
                await correoInexistente.Content.ReadAsStringAsync());
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }

    [Fact]
    public async Task SEG_IN_03_El_registro_rechaza_un_correo_ya_registrado()
    {
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();
        try
        {
            (await BooksyApi.RegistrarComprador(http, correo)).EnsureSuccessStatusCode();

            var segundo = await BooksyApi.RegistrarComprador(http, correo);

            // En el walkthrough (W-08) el autor dijo que el sistema no permite el registro duplicado.
            Assert.Equal(HttpStatusCode.BadRequest, segundo.StatusCode);
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }
}
