using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Tests.Services;

// Covers the required cases from spec-tecnica-captacion-cadenas.md section 2.3. Only the pure
// Evaluar(Lead, Cadena, CadenaPerfil) method is under test — EvaluarAsync's DB-loading half needs
// no coverage of its own beyond "it calls Evaluar with what it loaded".
public class EvaluacionCadenasServiceTests
{
    private static readonly EvaluacionCadenasService Service = new(null!);

    private static Lead MakeLead(
        decimal? superficie = null, decimal? frente = null, decimal? fondo = null,
        bool? esEsquina = null, int? vialidades = null,
        LandTenureType? regimen = null, bool? libreGravamen = null, bool? usoSueloCompatible = null) => new()
    {
        Name = "Test", Phone = "0000000000", Location = "Test",
        LotSizeSqm = superficie, FrenteM = frente, FondoM = fondo,
        EsEsquina = esEsquina, NumVialidadesPrincipales = vialidades,
        Regimen = regimen, LibreGravamen = libreGravamen, UsoSueloCompatible = usoSueloCompatible
    };

    // Mirrors the real Oxxo perfil seeded in ApplicationDbContext (8 criterios, 5 excluyentes).
    private static (Cadena Cadena, CadenaPerfil Perfil) MakeOxxoPerfil()
    {
        var cadena = new Cadena { Id = Guid.NewGuid(), Slug = "oxxo", Nombre = "Oxxo" };
        var perfil = new CadenaPerfil
        {
            Id = Guid.NewGuid(),
            CadenaId = cadena.Id,
            VerificadoEn = new DateOnly(2026, 11, 27),
            Criterios = new List<CadenaCriterio>
            {
                new() { Codigo = "superficie_m2", Operador = CriterioOperador.Gte, ValorMin = 300, Excluyente = true, Peso = 1, EtiquetaUsuario = "Superficie mínima 300 m²" },
                new() { Codigo = "frente_m", Operador = CriterioOperador.Gte, ValorMin = 15, Excluyente = true, Peso = 1, EtiquetaUsuario = "Frente mínimo 15 m" },
                new() { Codigo = "fondo_m", Operador = CriterioOperador.Gte, ValorMin = 18, Excluyente = false, Peso = 2, EtiquetaUsuario = "Fondo deseable 18 m" },
                new() { Codigo = "es_esquina", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Debe ser esquina" },
                new() { Codigo = "vialidades_principales", Operador = CriterioOperador.Gte, ValorMin = 2, Excluyente = false, Peso = 2, EtiquetaUsuario = "2+ vialidades" },
                new() { Codigo = "regimen_propiedad", Operador = CriterioOperador.In, ValorTexto = "Privado", Excluyente = true, Peso = 1, EtiquetaUsuario = "Régimen privado" },
                new() { Codigo = "libre_gravamen", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Libre de gravamen" },
                new() { Codigo = "uso_suelo_compatible", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Uso de suelo compatible" }
            }
        };
        return (cadena, perfil);
    }

    [Fact]
    public void Evaluar_TerrenoChicoSinFrente_NoCumpleConDosExcluyentesFallidos()
    {
        var (cadena, perfil) = MakeOxxoPerfil();
        // 116 m², 7 m de frente — el caso exacto del reporte citado en el spec.
        var lead = MakeLead(superficie: 116, frente: 7, fondo: 20, esEsquina: true, vialidades: 2,
            regimen: LandTenureType.Privado, libreGravamen: true, usoSueloCompatible: true);

        var resultado = Service.Evaluar(lead, cadena, perfil);

        Assert.Equal(VeredictoCadena.NoCumple, resultado.Veredicto);
        var fallidos = resultado.Criterios.Count(c => c.Excluyente && c.Estado == EstadoCriterio.NoCumple);
        Assert.Equal(2, fallidos);
    }

    [Fact]
    public void Evaluar_SinFrenteNiFondo_PosibleConBajaConfianza()
    {
        var (cadena, perfil) = MakeOxxoPerfil();
        var lead = MakeLead(superficie: 320, esEsquina: true, vialidades: 2,
            regimen: LandTenureType.Privado, libreGravamen: true, usoSueloCompatible: true);
        // frente_m/fondo_m left null on purpose.

        var resultado = Service.Evaluar(lead, cadena, perfil);

        // Posible here specifically because frente_m is an EXCLUYENTE criterio with no value yet
        // (excluyente_faltante), not because the score itself is low — the evaluated criteria all
        // pass, so confianza (70%, 2 of 10 peso points unevaluated) alone wouldn't have forced this.
        Assert.Equal(VeredictoCadena.Posible, resultado.Veredicto);
        Assert.True(resultado.Confianza < 100, $"Expected confianza < 100, got {resultado.Confianza}");
        Assert.Contains("Frente mínimo 15 m", resultado.DatosPorCapturar);
        Assert.Contains("Fondo deseable 18 m", resultado.DatosPorCapturar);
    }

    [Fact]
    public void Evaluar_FichaCompletaQueCumpleTodo_CumpleConConfianzaTotal()
    {
        var (cadena, perfil) = MakeOxxoPerfil();
        var lead = MakeLead(superficie: 320, frente: 16, fondo: 20, esEsquina: true, vialidades: 2,
            regimen: LandTenureType.Privado, libreGravamen: true, usoSueloCompatible: true);

        var resultado = Service.Evaluar(lead, cadena, perfil);

        Assert.Equal(VeredictoCadena.Cumple, resultado.Veredicto);
        Assert.Equal(100, resultado.Confianza);
        Assert.Equal(100, resultado.Puntaje);
        Assert.Empty(resultado.DatosPorCapturar);
    }

    [Fact]
    public void Evaluar_CriterioConValorMinNulo_NoRevientaYReportaFaltaDato()
    {
        var cadena = new Cadena { Id = Guid.NewGuid(), Slug = "test", Nombre = "Test" };
        var perfil = new CadenaPerfil
        {
            Id = Guid.NewGuid(),
            CadenaId = cadena.Id,
            Criterios = new List<CadenaCriterio>
            {
                // ValorMin left null for a Gte criterio — a misconfigured seed row, not a crash.
                new() { Codigo = "superficie_m2", Operador = CriterioOperador.Gte, ValorMin = null, Excluyente = true, Peso = 1, EtiquetaUsuario = "Superficie" }
            }
        };
        var lead = MakeLead(superficie: 320);

        var resultado = Service.Evaluar(lead, cadena, perfil);

        Assert.Equal(EstadoCriterio.FaltaDato, resultado.Criterios.Single().Estado);
        Assert.Equal(VeredictoCadena.Posible, resultado.Veredicto);
    }

    [Fact]
    public void Evaluar_CodigoDesconocido_ReportaFaltaDatoSinExcepcion()
    {
        var cadena = new Cadena { Id = Guid.NewGuid(), Slug = "test", Nombre = "Test" };
        var perfil = new CadenaPerfil
        {
            Id = Guid.NewGuid(),
            CadenaId = cadena.Id,
            Criterios = new List<CadenaCriterio>
            {
                new() { Codigo = "trafico_vehicular_aforo", Operador = CriterioOperador.Gte, ValorMin = 500, Excluyente = false, Peso = 1, EtiquetaUsuario = "Aforo" }
            }
        };
        var lead = MakeLead(superficie: 320);

        var resultado = Service.Evaluar(lead, cadena, perfil);

        Assert.Equal(EstadoCriterio.FaltaDato, resultado.Criterios.Single().Estado);
    }
}
