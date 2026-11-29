using System.Net.Http.Json;

// Las pruebas comparten el mismo backend y Booksy escribe los JSON sin bloqueo (D-14):
// se ejecutan en serie para que una prueba no corrompa los datos de otra.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Booksy.Tests.Soporte;

/// <summary>
/// Cliente HTTP contra el backend de Booksy en ejecución. La URL sale de BOOKSY_API_URL
/// (el CI la define); si no existe, se usa http://localhost:5000, el puerto de launchSettings.json.
/// Son pruebas de caja negra: no modifican el código de Booksy.
/// </summary>
public static class BooksyApi
{
    public static readonly Uri BaseUrl =
        new(Environment.GetEnvironmentVariable("BOOKSY_API_URL") ?? "http://localhost:5000");

    public static HttpClient Cliente() => new() { BaseAddress = BaseUrl, Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Correo único para no chocar con usuarios reales ni con otras corridas.</summary>
    public static string CorreoDePrueba() => $"qa.{Guid.NewGuid():N}@est.ucab.edu.ve";

    public const string ClaveDePrueba = "ClaveQA-2026!";

    public static Task<HttpResponseMessage> RegistrarComprador(HttpClient http, string correo) =>
        http.PostAsJsonAsync("/api/buyer/register", new
        {
            email = correo,
            firstName = "Prueba",
            lastName = "QA",
            age = 21,
            password = ClaveDePrueba,
        });

    public static Task<HttpResponseMessage> IniciarSesion(HttpClient http, string correo, string clave) =>
        http.PostAsJsonAsync("/api/buyer/login", new Dictionary<string, string>
        {
            ["_email"] = correo,
            ["_password"] = clave,
        });

    /// <summary>
    /// Limpieza: borra todas las cuentas con ese correo. Usa el mismo endpoint sin
    /// autenticación que la prueba SEG_CO_01 reporta como defecto (D-03).
    /// </summary>
    public static async Task BorrarComprador(HttpClient http, string correo)
    {
        for (var i = 0; i < 5; i++)
        {
            var r = await http.DeleteAsync($"/api/buyer/delete?email={Uri.EscapeDataString(correo)}");
            if (!r.IsSuccessStatusCode) break;
        }
    }
}
