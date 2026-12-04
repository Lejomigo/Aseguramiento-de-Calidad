using System.Net.Http.Json;
using System.Text.Json;

namespace Booksy.Tests.Soporte;

/// <summary>
/// Escenarios de compra y venta para las pruebas de integración y de sistema (KAN-263).
/// Cada prueba crea sus propios datos (vendedor, libro y compradores con id y correo únicos)
/// para no depender de los datos de ejemplo de Booksy ni de otras pruebas.
/// Booksy no tiene endpoint para borrar vendedores: los vendedores de prueba quedan en
/// sellers.json. En el CI no importa, porque cada run empieza con una copia limpia.
/// </summary>
public static class Escenarios
{
    private static readonly Random Azar = new();

    public static int IdUnico() => Azar.Next(1_000_000, 9_000_000);

    public static object Vendedor(string correo, int id, params object[] catalogo) => new Dictionary<string, object>
    {
        ["_email"] = correo,
        ["_firstName"] = "Vendedor",
        ["_lastName"] = "QA",
        ["_age"] = 30,
        ["_password"] = BooksyApi.ClaveDePrueba,
        ["_bankName"] = "Banco QA",
        ["_id"] = id,
        ["_phoneNumber"] = "04120000000",
        ["_catalog"] = catalogo,
        ["_ratings"] = Array.Empty<float>(),
        ["_salesHistory"] = Array.Empty<object>(),
    };

    public static Dictionary<string, object> Libro(int id, object vendedor, float costo = 12.5f) => new()
    {
        ["_urlImg"] = "https://example.com/portada.jpg",
        ["_id"] = id,
        ["_nameBook"] = $"Libro QA {id}",
        ["_subtitle"] = "Prueba",
        ["_series"] = "QA",
        ["_author"] = "Equipo 16",
        ["_language"] = "Español",
        ["_publisher"] = "UCAB",
        ["_bookCover"] = "Blanda",
        ["_typeBook"] = "Físico",
        ["_bookVolume"] = "01",
        ["_bookHeight"] = 20f,
        ["_bookWidth"] = 14f,
        ["_categoryList"] = new[] { "Académica" },
        ["_numPages"] = 100,
        ["_publishYear"] = new DateTime(2020, 1, 1),
        ["_cost"] = costo,
        ["_description"] = "Libro creado por las pruebas de seguridad",
        ["_seller"] = vendedor,
    };

    public static Task<HttpResponseMessage> RegistrarVendedor(HttpClient http, object vendedor) =>
        http.PostAsJsonAsync("/api/seller/register", vendedor);

    public static Task<HttpResponseMessage> PublicarLibro(HttpClient http, object libro) =>
        http.PostAsJsonAsync("/api/Books", libro);

    public static Task<HttpResponseMessage> BorrarLibro(HttpClient http, int id) =>
        http.DeleteAsync($"/api/Books/Delete?id={id}");

    public static Task<HttpResponseMessage> Comprar(HttpClient http, string correo, int libroId) =>
        http.PostAsJsonAsync("/api/buyer/confirm-purchase", new { email = correo, bookId = libroId });

    public static Task<HttpResponseMessage> AnularCompra(HttpClient http, string correo, int libroId)
    {
        var solicitud = new HttpRequestMessage(HttpMethod.Delete, "/api/buyer/delete-purchase")
        {
            Content = JsonContent.Create(new { email = correo, bookId = libroId }),
        };
        return http.SendAsync(solicitud);
    }

    /// <summary>Ids de los libros en el historial de compras del comprador (vacío si no existe).</summary>
    public static async Task<List<int>> LibrosComprados(HttpClient http, string correo)
    {
        var r = await http.GetAsync($"/api/buyer/purchases?email={Uri.EscapeDataString(correo)}");
        if (!r.IsSuccessStatusCode) return new();
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return doc.RootElement.EnumerateArray()
            .Select(c => Prop(c, "book"))
            .Where(b => b.HasValue)
            .Select(b => Prop(b!.Value, "_id")!.Value.GetInt32())
            .ToList();
    }

    public static async Task<bool> LibroEnCatalogo(HttpClient http, int id) =>
        (await http.GetAsync($"/api/Books/{id}")).IsSuccessStatusCode;

    /// <summary>Ventas (no borradas) registradas para un libro.</summary>
    public static async Task<List<JsonElement>> VentasDelLibro(HttpClient http, int libroId)
    {
        using var doc = JsonDocument.Parse(await http.GetStringAsync("/api/ventas"));
        return doc.RootElement.EnumerateArray()
            .Where(v => Prop(v, "libroId")?.GetInt32() == libroId)
            .Where(v => Prop(v, "isDeleted")?.GetBoolean() != true)
            .Select(v => v.Clone())
            .ToList();
    }

    /// <summary>Propiedad JSON sin distinguir mayúsculas (Booksy mezcla PascalCase y camelCase).</summary>
    public static JsonElement? Prop(JsonElement e, string nombre)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in e.EnumerateObject())
            if (string.Equals(p.Name, nombre, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    /// <summary>
    /// Vendedor nuevo con un libro nuevo en su catálogo y publicado: así confirm-purchase
    /// encuentra al vendedor y registra la venta. Devuelve el id del libro y el correo del vendedor.
    /// </summary>
    public static async Task<(int LibroId, string CorreoVendedor)> LibroConVendedor(HttpClient http, float costo = 12.5f)
    {
        var correo = BooksyApi.CorreoDePrueba();
        var libroId = IdUnico();
        var vendedorSinCatalogo = Vendedor(correo, IdUnico());
        var libro = Libro(libroId, vendedorSinCatalogo, costo);
        (await RegistrarVendedor(http, Vendedor(correo, IdUnico(), libro))).EnsureSuccessStatusCode();
        (await PublicarLibro(http, libro)).EnsureSuccessStatusCode();
        return (libroId, correo);
    }

    /// <summary>Comprador nuevo registrado; el llamador lo borra con BooksyApi.BorrarComprador.</summary>
    public static async Task<string> CompradorNuevo(HttpClient http)
    {
        var correo = BooksyApi.CorreoDePrueba();
        (await BooksyApi.RegistrarComprador(http, correo)).EnsureSuccessStatusCode();
        return correo;
    }
}
