using System.Net;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Sistema;

/// <summary>Confidencialidad (caja negra): protección del canal (SEG-CO-06).</summary>
public class TransporteTests
{
    [SkippableFact]
    public async Task SEG_CO_06_D17_La_API_no_acepta_HTTP_sin_cifrar()
    {
        Skip.If(BooksyApi.BaseUrl.Scheme != "http", "BOOKSY_API_URL ya usa https; esta prueba necesita la URL http.");

        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = BooksyApi.BaseUrl,
            Timeout = TimeSpan.FromSeconds(15),
        };
        var respuesta = await http.GetAsync("/api/Books");

        // ASVS V12.2.1: sin TLS no se sirven datos; a lo sumo se redirige a https.
        var redirige = respuesta.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect
            or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect
            && respuesta.Headers.Location?.Scheme == "https";
        Assert.True(redirige, $"La API respondió {(int)respuesta.StatusCode} por HTTP sin cifrar.");
    }
}
