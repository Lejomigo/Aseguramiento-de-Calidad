using backend.services;

namespace Booksy.Tests.Unitarias;

/// <summary>
/// Validación de entradas en el servicio de registro (caja blanca, KAN-264).
/// BuyerService guarda en models/data/buyers.json relativo a la carpeta de trabajo; el
/// constructor crea esa carpeta dentro de bin/ para que las pruebas no toquen los datos reales.
/// También crea book.json, buyers.json y sellers.json vacíos: BookRepository lee book.json sin
/// comprobar que exista y, si falta, BuyerService no se puede crear y la prueba fallaría por el
/// entorno y no por Booksy.
/// </summary>
public class ValidacionServicioTests
{
    private readonly BuyerService _servicio;

    public ValidacionServicioTests()
    {
        var carpeta = Path.Combine("models", "data");
        Directory.CreateDirectory(carpeta);
        foreach (var archivo in new[] { "book.json", "buyers.json", "sellers.json" })
        {
            var ruta = Path.Combine(carpeta, archivo);
            if (!File.Exists(ruta)) File.WriteAllText(ruta, "[]");
        }
        _servicio = new BuyerService();
    }

    private static BuyerDTO Dto(string nombre = "Ana", string clave = "Segura#2026") => new()
    {
        Email = $"unit.{Guid.NewGuid():N}@est.ucab.edu.ve",
        FirstName = nombre,
        LastName = "Pérez",
        Age = 21,
        Password = clave,
    };

    [Theory]
    [InlineData("", "Segura#2026")]   // nombre vacío
    [InlineData("Ana", "")]           // contraseña vacía
    public void SEG_IN_03_D13_El_registro_rechaza_campos_vacios(string nombre, string clave)
    {
        // ASVS V2.2.1: validación positiva en el backend; el ERS (HU1) exige todos los campos.
        Assert.ThrowsAny<Exception>(() => _servicio.RegisterBuyer(Dto(nombre, clave)));
    }

    [Fact]
    public void SEG_AU_05_El_registro_rechaza_contrasenas_de_menos_de_8_caracteres()
    {
        // Análisis de valores límite: 7 caracteres (inválido) y 8 (válido). ASVS V6.2.1.
        Assert.ThrowsAny<Exception>(() => _servicio.RegisterBuyer(Dto(clave: "Abc#123")));
        var valido = _servicio.RegisterBuyer(Dto(clave: "Abc#1234"));
        Assert.NotNull(valido);
    }

    [Theory]
    [InlineData("12345678")]
    [InlineData("password")]
    public void SEG_AU_06_El_registro_rechaza_contrasenas_comunes(string clave)
    {
        // ASVS V6.2.4: comparar con una lista de contraseñas comunes.
        Assert.ThrowsAny<Exception>(() => _servicio.RegisterBuyer(Dto(clave: clave)));
    }
}
