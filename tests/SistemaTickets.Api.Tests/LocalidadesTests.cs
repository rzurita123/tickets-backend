using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SistemaTickets.Api.Controllers;
using SistemaTickets.Domain.Usuarios;
using SistemaTickets.Infrastructure.Persistencia;
using SistemaTickets.Infrastructure.Seguridad;

namespace SistemaTickets.Api.Tests;

public class LocalidadesTests(FabricaApi factory) : IClassFixture<FabricaApi>
{
    [Fact]
    public async Task Las_localidades_vienen_con_su_departamento()
    {
        var cliente = await factory.ClienteConSesion("vpereira");

        var departamentos = (await cliente.GetFromJsonAsync<List<DepartamentoDto>>("/api/departamentos"))!;
        var localidades = (await cliente.GetFromJsonAsync<List<LocalidadDto>>("/api/localidades"))!;

        Assert.Equal(28, departamentos.Count);
        Assert.Equal("Montevideo", departamentos[0].Nombre);
        Assert.All(localidades, l => Assert.NotNull(l.DepartamentoId));
        Assert.Equal(["Pando", "San Ramón"], localidades.Where(l => l.Nombre == "Tala").Select(l => l.Departamento!).Order());
        Assert.Equal(6, localidades.Single(l => l.Nombre == "Lagomar").NumeroDepartamento);
        Assert.Equal(["Banca de Artigas", "Ciudad de Artigas", "Bella Unión"], localidades.Where(l => l.NumeroDepartamento == 2).Select(l => l.Nombre));
    }

    [Fact]
    public async Task Una_base_anterior_conserva_sus_localidades_y_las_ubica()
    {
        await using var conexion = new SqliteConnection("Data Source=:memory:");
        await conexion.OpenAsync();
        await using var contexto = new ContextoTickets(new DbContextOptionsBuilder<ContextoTickets>().UseSqlite(conexion).Options);
        await contexto.Database.EnsureCreatedAsync();
        contexto.Localidades.AddRange(new Localidad { Nombre = "Pando" }, new Localidad { Nombre = "Trinidad" }, new Localidad { Nombre = "Canelones" });
        await contexto.SaveChangesAsync();
        var ids = await contexto.Localidades.ToDictionaryAsync(l => l.Nombre, l => l.Id);

        await DatosIniciales.CargarAsync(contexto, new HashContrasenasPbkdf2(), null);

        var localidades = await contexto.Localidades.AsNoTracking().ToListAsync();
        var departamentos = await contexto.Departamentos.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Nombre);
        string Departamento(int id) => departamentos[localidades.Single(l => l.Id == id).DepartamentoId!.Value];
        Assert.Equal("Ciudad de Pando", localidades.Single(l => l.Id == ids["Pando"]).Nombre);
        Assert.Equal("Pando", Departamento(ids["Pando"]));
        Assert.Equal("Flores", localidades.Single(l => l.Id == ids["Trinidad"]).Nombre);
        Assert.Equal("Canelones", Departamento(ids["Canelones"]));
        Assert.Equal(103, localidades.Count);
    }
}
