using System.Reflection;
using Microsoft.AspNetCore.Mvc;

namespace Booksy.Tests.Unitarias;

/// <summary>
/// Construcción con calidad (caja blanca): inversión de dependencias en los controladores.
/// Si un controlador crea su servicio con new, sus controles de seguridad no se pueden
/// probar de forma aislada (SEG-CC-01, defecto D-20).
/// </summary>
public class DisenoTests
{
    [Fact]
    public void SEG_CC_01_D20_Los_controladores_reciben_sus_dependencias_por_constructor()
    {
        var controladores = typeof(backend.controllers.BooksController).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();
        Assert.NotEmpty(controladores);

        var sinInyeccion = controladores
            .Where(t => t.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                         .All(c => c.GetParameters().Length == 0))
            .Select(t => t.Name)
            .OrderBy(n => n)
            .ToList();

        // El mensaje de la falla nombra los controladores que crean sus dependencias con new.
        Assert.True(sinInyeccion.Count == 0,
            "Controladores sin inyección por constructor: " + string.Join(", ", sinInyeccion));
    }
}
