using System.Net;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Sistema;

/// <summary>Resistencia (caja negra): defensa ante ataques automatizados (SEG-RS-01, SEG-RS-02).</summary>
public class ResistenciaTests
{
    [Fact]
    public async Task SEG_RS_01_D16_El_inicio_de_sesion_se_bloquea_tras_intentos_fallidos()
    {
        using var http = BooksyApi.Cliente();
        var correo = await Escenarios.CompradorNuevo(http);
        try
        {
            var codigos = new List<HttpStatusCode>();
            for (var i = 0; i < 10; i++)
                codigos.Add((await BooksyApi.IniciarSesion(http, correo, $"clave-mala-{i}")).StatusCode);

            // ASVS V6.3.1: tras varios fallos la API limita (429) o bloquea la cuenta (423).
            Assert.True(codigos.Any(c => c is HttpStatusCode.TooManyRequests or HttpStatusCode.Locked),
                "10 intentos fallidos seguidos no activaron ningún bloqueo: " + string.Join(",", codigos.Select(c => (int)c)));
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }

    [Fact]
    public async Task SEG_RS_02_Las_llamadas_excesivas_reciben_limite_de_tasa()
    {
        using var http = BooksyApi.Cliente();

        // 100 solicitudes en ráfaga, en lotes de 10 para no saturar el runner del CI.
        var codigos = new List<HttpStatusCode>();
        for (var lote = 0; lote < 10; lote++)
        {
            var respuestas = await Task.WhenAll(Enumerable.Range(0, 10)
                .Select(_ => BooksyApi.IniciarSesion(http, BooksyApi.CorreoDePrueba(), "x")));
            codigos.AddRange(respuestas.Select(r => r.StatusCode));
        }

        // ASVS V2.4.1: limitación de tasa en funciones sensibles.
        Assert.Contains(HttpStatusCode.TooManyRequests, codigos);
    }
}
