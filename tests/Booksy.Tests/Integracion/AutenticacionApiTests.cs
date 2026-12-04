using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Integracion;

/// <summary>
/// Autenticidad (caja gris): mecanismo de sesión y vías de inicio de sesión
/// (SEG-AU-01, SEG-AU-02, SEG-AU-03).
/// </summary>
public class AutenticacionApiTests
{
    /// <summary>Token de sesión de la respuesta: campo token/accessToken o cookie. Null si no hay.</summary>
    private static async Task<string?> Token(HttpResponseMessage r)
    {
        if (r.Headers.TryGetValues("Set-Cookie", out var cookies)) return string.Join(";", cookies);
        var cuerpo = await r.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(cuerpo)) return null;
        using var doc = JsonDocument.Parse(cuerpo);
        foreach (var nombre in new[] { "token", "accessToken", "access_token", "jwt" })
            if (Escenarios.Prop(doc.RootElement, nombre) is { ValueKind: JsonValueKind.String } t)
                return t.GetString();
        return null;
    }

    [Fact]
    public async Task SEG_AU_01_D03_El_inicio_de_sesion_emite_un_token_de_sesion()
    {
        using var http = BooksyApi.Cliente();
        var correo = await Escenarios.CompradorNuevo(http);
        try
        {
            var login = await BooksyApi.IniciarSesion(http, correo, BooksyApi.ClaveDePrueba);
            Assert.True(login.IsSuccessStatusCode);

            // ASVS V7.2.1: el servidor emite un token y lo verifica en cada solicitud.
            Assert.False(string.IsNullOrEmpty(await Token(login)), "El inicio de sesión no emitió ningún token ni cookie de sesión.");
            var sinToken = await http.GetAsync($"/api/buyer/purchases?email={Uri.EscapeDataString(correo)}");
            Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }

    [Fact]
    public async Task SEG_AU_02_D03_Cada_inicio_de_sesion_genera_un_token_nuevo()
    {
        using var http = BooksyApi.Cliente();
        var correo = await Escenarios.CompradorNuevo(http);
        try
        {
            var t1 = await Token(await BooksyApi.IniciarSesion(http, correo, BooksyApi.ClaveDePrueba));
            var t2 = await Token(await BooksyApi.IniciarSesion(http, correo, BooksyApi.ClaveDePrueba));

            // ASVS V7.2.4: token nuevo en cada autenticación.
            Assert.False(t1 is null || t2 is null, "El inicio de sesión no emite token, así que no se puede renovar.");
            Assert.NotEqual(t1, t2);
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }

    [Fact]
    public async Task SEG_AU_03_D10_El_vendedor_puede_iniciar_sesion_por_la_API()
    {
        using var http = BooksyApi.Cliente();
        var correo = BooksyApi.CorreoDePrueba();
        (await Escenarios.RegistrarVendedor(http, Escenarios.Vendedor(correo, Escenarios.IdUnico()))).EnsureSuccessStatusCode();

        // Es la ruta que llama el frontend (services/Perfil/sellerService.js).
        var respuesta = await http.PostAsync("/api/seller/login", JsonContent.Create(new Dictionary<string, string>
        {
            ["_email"] = correo,
            ["_password"] = BooksyApi.ClaveDePrueba,
        }));

        // ASVS V6.3.4: compradores y vendedores se autentican por vías documentadas.
        Assert.NotEqual(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.True(respuesta.IsSuccessStatusCode, $"El inicio de sesión del vendedor respondió {(int)respuesta.StatusCode}.");
    }
}
