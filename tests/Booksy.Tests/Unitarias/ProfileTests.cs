using System.Text.Json;
using backend.models;

namespace Booksy.Tests.Unitarias;

/// <summary>
/// Pruebas unitarias (caja blanca) del modelo de perfil: Profile y Buyer.
/// Cada prueba afirma el comportamiento seguro que pide la tabla de especificaciones;
/// si falla, la falla confirma el defecto de la inspección que lleva en el nombre.
/// </summary>
public class ProfileTests
{
    private const string Clave = "Secreta-123!";

    private static Buyer NuevoComprador() =>
        new("unitaria@est.ucab.edu.ve", "Ana", "Pérez", 21, Clave);

    [Fact]
    public void SEG_CO_05_D01_La_contrasena_no_se_guarda_en_texto_plano()
    {
        var comprador = NuevoComprador();

        // ASVS V11.4.2: debe guardarse el resultado de una función de derivación de claves.
        Assert.NotEqual(Clave, comprador.Password);
    }

    [Fact]
    public void SEG_CO_03_D02_El_perfil_serializado_no_incluye_la_contrasena()
    {
        var json = JsonSerializer.Serialize(NuevoComprador());

        // Es el mismo serializador que usa ASP.NET Core para responder Ok(buyer).
        Assert.DoesNotContain(Clave, json);
        Assert.DoesNotContain("_password", json);
    }

    [Fact]
    public void SEG_AU_07_Cambiar_la_contrasena_exige_la_actual()
    {
        var comprador = NuevoComprador();

        Assert.Throws<UnauthorizedAccessException>(
            () => comprador.changePassword("clave-equivocada", "Nueva-456!"));
        Assert.True(comprador.verifyPassword(Clave));
    }
}
