using System.Net;
using Booksy.Tests.Soporte;

namespace Booksy.Tests.Integracion;

/// <summary>Integridad (caja gris): validación de entradas en el backend (SEG-IN-03).</summary>
public class ValidacionApiTests
{
    [Theory]
    [InlineData("gmail.com")]                 // dominio ajeno
    [InlineData("ucab.edu.ve.atacante.com")]  // contiene «ucab.edu.ve» pero no termina en él
    public async Task SEG_IN_03_D09_El_registro_rechaza_un_correo_que_no_es_UCAB(string dominio)
    {
        using var http = BooksyApi.Cliente();
        var correo = $"qa.{Guid.NewGuid():N}@{dominio}";
        try
        {
            var respuesta = await BooksyApi.RegistrarComprador(http, correo);

            // ERS, HU1: «El correo debe tener el dominio UCAB». Hoy solo lo revisa el frontend (D-09).
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }
        finally
        {
            await BooksyApi.BorrarComprador(http, correo);
        }
    }
}
