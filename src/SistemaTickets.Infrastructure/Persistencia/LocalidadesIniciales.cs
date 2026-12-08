using Microsoft.EntityFrameworkCore;
using SistemaTickets.Domain.Usuarios;

namespace SistemaTickets.Infrastructure.Persistencia;

/// Departamentos y localidades de ORMEN (entorno de testing).
internal static class LocalidadesIniciales
{
    public static readonly (int Numero, string Nombre, string[] Localidades)[] Departamentos =
    [
        (1, "Montevideo", ["Banca de Montevideo"]),
        (2, "Artigas", ["Banca de Artigas", "Ciudad de Artigas", "Bella Unión"]),
        (3, "Canelones", ["Banca de Canelones", "Canelones"]),
        (4, "Las Piedras", ["Banca de Las Piedras"]),
        (5, "Santa Lucía", ["Banca de Santa Lucía", "Santa Lucía"]),
        (6, "Pando", [
            "Banca de Pando", "Ciudad de Pando", "Atlántida Agencia", "Atlántida Sucursal", "Barros Blancos", "La Floresta",
            "Migues 9", "Migues 22", "Solymar", "Paso Carrasco", "Joaquín Suárez 11", "Joaquín Suárez 23", "Lagomar",
            "Sauce", "Tala", "San Jacinto",
        ]),
        (7, "San Ramón", ["Banca de San Ramón", "Ciudad de San Ramón", "San Bautista", "Tala", "Migues", "Montes"]),
        (8, "Cerro Largo", ["Banca de Cerro Largo"]),
        (9, "Rosario", [
            "Banca de Rosario", "Ciudad de Rosario", "Nueva Helvecia", "Tarariras", "Florencio Sánchez", "Colonia Valdense",
            "Juan Lacaze", "Colonia del Sacramento",
        ]),
        (10, "Carmelo", [
            "Banca de Carmelo", "Ciudad de Carmelo", "Ombúes de Lavalle", "Nueva Palmira - Agencia 10",
            "Nueva Palmira - Agencia 11", "Agencia Lerga",
        ]),
        (11, "Durazno", ["Banca de Durazno", "Ciudad de Durazno", "Galarza", "Sarandí del Yi", "Carmen", "Centenario", "San Jorge"]),
        (12, "Flores", ["Banca de Flores", "Flores"]),
        (13, "Florida", ["Banca de Florida", "Ciudad de Florida", "Sarandí Grande", "Casupá"]),
        (15, "Lavalleja", ["Banca de Lavalleja"]),
        (16, "Batlle y Ordóñez", ["Banca de Batlle y Ordóñez", "Ciudad de Batlle y Ordóñez", "José Pedro Varela"]),
        (17, "Maldonado", ["Banca de Maldonado"]),
        (18, "Paysandú", ["Banca de Paysandú", "Ciudad de Paysandú", "Guichón"]),
        (19, "Fray Bentos", ["Banca de Fray Bentos", "Ciudad de Fray Bentos", "Nuevo Berlín"]),
        (20, "Young", ["Banca de Young", "Young"]),
        (21, "Rivera", ["Banca de Rivera", "Ciudad de Rivera", "Tranqueras", "Tranqueras 2", "Minas de Corrales", "Vichadero"]),
        (22, "Rocha", ["Banca de Rocha", "Ciudad de Rocha", "Rocha 5", "La Paloma", "Castillos", "Chuy"]),
        (23, "Lascano", ["Banca de Lascano"]),
        (24, "Salto", ["Banca de Salto", "Agencias Agrupadas", "Agencias 9, 10 y 11"]),
        (25, "San José", ["Banca de San José"]),
        (26, "Soriano", ["Banca de Soriano", "Mercedes", "Cardona", "Dolores"]),
        (27, "Tacuarembó", ["Banca de Tacuarembó"]),
        (28, "Paso de los Toros", [
            "Banca de Paso de los Toros", "San Gregorio de Polanco", "Paso de los Toros Agencia 4", "Paso de los Toros Agencia 7",
        ]),
        (29, "Treinta y Tres", ["Banca de Treinta y Tres", "Ciudad de Treinta y Tres", "Cerro Chato", "Vergara", "Santa Clara"]),
    ];

    /// Nombres de la primera carga, sin departamento: se renombran para conservar sus tickets y usuarios.
    private static readonly Dictionary<string, string> Anteriores = new()
    {
        ["Artigas"] = "Ciudad de Artigas",
        ["Carmelo"] = "Ciudad de Carmelo",
        ["Durazno"] = "Ciudad de Durazno",
        ["Florida"] = "Ciudad de Florida",
        ["Pando"] = "Ciudad de Pando",
        ["Paysandú"] = "Ciudad de Paysandú",
        ["Rosario"] = "Ciudad de Rosario",
        ["Trinidad"] = "Flores",
    };

    /// Agrega lo que falte y asocia cada localidad a su departamento. Se puede correr en cada arranque.
    public static async Task SincronizarAsync(ContextoTickets contexto, CancellationToken cancelacion = default)
    {
        var departamentos = await contexto.Departamentos.ToListAsync(cancelacion);
        foreach (var (numero, nombre, _) in Departamentos)
        {
            if (departamentos.All(d => d.Numero != numero))
            {
                departamentos.Add(contexto.Departamentos.Add(new Departamento { Numero = numero, Nombre = nombre }).Entity);
            }
        }

        if (contexto.ChangeTracker.HasChanges())
        {
            await contexto.SaveChangesAsync(cancelacion);
        }

        var localidades = await contexto.Localidades.ToListAsync(cancelacion);
        foreach (var localidad in localidades.Where(l => l.DepartamentoId is null))
        {
            if (Anteriores.TryGetValue(localidad.Nombre, out var nuevo) && localidades.All(l => l.Nombre != nuevo))
            {
                localidad.Nombre = nuevo;
            }
        }

        foreach (var (numero, _, nombres) in Departamentos)
        {
            var departamentoId = departamentos.Single(d => d.Numero == numero).Id;
            for (var i = 0; i < nombres.Length; i++)
            {
                var nombre = nombres[i];
                var existente = localidades.FirstOrDefault(l => l.DepartamentoId == departamentoId && l.Nombre == nombre)
                    ?? localidades.FirstOrDefault(l => l.DepartamentoId is null && l.Nombre == nombre);
                if (existente is null)
                {
                    localidades.Add(contexto.Localidades.Add(new Localidad { Nombre = nombre, DepartamentoId = departamentoId, Orden = i + 1 }).Entity);
                }
                else
                {
                    existente.DepartamentoId = departamentoId;
                    existente.Orden = i + 1;
                }
            }
        }

        if (contexto.ChangeTracker.HasChanges())
        {
            await contexto.SaveChangesAsync(cancelacion);
        }
    }

    /// Id de una localidad por departamento y nombre.
    public static async Task<int?> IdAsync(ContextoTickets contexto, int numeroDepartamento, string nombre, CancellationToken cancelacion = default) =>
        await contexto.Localidades
            .Where(l => l.Nombre == nombre && contexto.Departamentos.Any(d => d.Id == l.DepartamentoId && d.Numero == numeroDepartamento))
            .Select(l => (int?)l.Id)
            .FirstOrDefaultAsync(cancelacion);
}
