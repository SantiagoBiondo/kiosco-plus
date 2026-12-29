using KioscoRockAndRoll.Dominio;
using KioscoRockAndRoll.Dominio.Entidades;

namespace KioscoRockAndRoll.Tests.Dominio;

public class ReglasDeCobroTests
{
    private const long Cigarrillos = 7;
    private const long Tabacos = 9;
    private static readonly ReglasDeCobro Reglas = new([new RecargoDeRubro(Cigarrillos, 200)], 500);

    private static readonly Producto Atado = Producto.Restaurar(1, "779001", "Marlboro x20", 4000, 5000, 10, 0, categoriaId: Cigarrillos);
    private static readonly Producto Suelto = Producto.Restaurar(2, "101", "Cigarrillo suelto", 200, 300, 0, 0,
        categoriaId: Cigarrillos, paqueteId: 1, unidadesPorPaquete: 20);
    private static readonly Producto Coca = Producto.Restaurar(3, "779002", "Coca", 900, 1500, 10, 0, categoriaId: 8);

    private static Carrito Carrito(params (Producto Producto, int Cantidad)[] items)
    {
        var carrito = new Carrito();
        foreach (var (producto, cantidad) in items)
            carrito.Agregar(producto, cantidad);
        return carrito;
    }

    [Fact]
    public void Recargo_UnaSolaVezPorVenta_SinImportarCuantosPaquetes()
    {
        var carrito = Carrito((Atado, 3), (Suelto, 3), (Coca, 1));

        Assert.Equal(200, Reglas.RecargoPorTransferencia(carrito));
    }

    [Fact]
    public void SoloSueltos_NoLlevanRecargo()
    {
        Assert.Equal(0, Reglas.RecargoPorTransferencia(Carrito((Suelto, 5), (Coca, 1))));
    }

    [Fact]
    public void TotalACobrar_SumaElRecargoSoloConTransferencia()
    {
        var carrito = Carrito((Atado, 2), (Coca, 1));   // 10000 + 1500

        Assert.Equal(11500, Reglas.TotalACobrar(carrito, conTransferencia: false));
        Assert.Equal(11700, Reglas.TotalACobrar(carrito, conTransferencia: true));
    }

    [Fact]
    public void SinRubroElegido_NoHayRecargo()
    {
        var carrito = Carrito((Atado, 2));
        Assert.Equal(0, new ReglasDeCobro([], 500).RecargoPorTransferencia(carrito));
    }

    // ---------- Varios rubros ----------

    private static readonly Producto Tabaco = Producto.Restaurar(4, "779003", "Tabaco armar 30g", 3000, 4000, 10, 0, categoriaId: Tabacos);
    private static readonly ReglasDeCobro DosRubros =
        new([new RecargoDeRubro(Cigarrillos, 200), new RecargoDeRubro(Tabacos, 300)], 500);

    [Fact]
    public void VariosRubros_CadaUnoSumaSuMontoUnaVez()
    {
        var carrito = Carrito((Atado, 2), (Tabaco, 3), (Coca, 1));

        Assert.Equal(200, DosRubros.RecargoDe(Atado));
        Assert.Equal(300, DosRubros.RecargoDe(Tabaco));
        Assert.Equal(0, DosRubros.RecargoDe(Coca));
        Assert.Equal(500, DosRubros.RecargoPorTransferencia(carrito));   // 200 + 300
    }

    [Fact]
    public void SoloUnRubroEnLaVenta_SoloSuRecargo()
    {
        Assert.Equal(300, DosRubros.RecargoPorTransferencia(Carrito((Tabaco, 2), (Coca, 1))));
    }

    [Fact]
    public void UnRubroNoPuedeEstarDosVeces()
    {
        Assert.Throws<ReglaDeNegocioException>(() =>
            new ReglasDeCobro([new RecargoDeRubro(Cigarrillos, 200), new RecargoDeRubro(Cigarrillos, 300)], 0));
    }

    [Fact]
    public void LosMontosNoPuedenSerNegativos()
    {
        Assert.Throws<ReglaDeNegocioException>(() => new ReglasDeCobro([new RecargoDeRubro(Cigarrillos, -1)], 0));
        Assert.Throws<ReglaDeNegocioException>(() => new ReglasDeCobro([], -1));
    }

    [Fact]
    public void UnRecargoEnCero_NoCuenta()
    {
        Assert.Empty(new ReglasDeCobro([new RecargoDeRubro(Cigarrillos, 0)], 0).Recargos);
    }

    [Fact]
    public void Iguales_SinImportarElOrden()
    {
        var otroOrden = new ReglasDeCobro([new RecargoDeRubro(Tabacos, 300), new RecargoDeRubro(Cigarrillos, 200)], 500);

        Assert.True(DosRubros.Iguales(otroOrden));
        Assert.False(DosRubros.Iguales(Reglas));
        Assert.False(DosRubros.Iguales(new ReglasDeCobro(DosRubros.Recargos, 1000)));
    }

    [Fact]
    public void LineasDeVenta_ElRecargoVaEnUnaSolaUnidad()
    {
        var carrito = Carrito((Atado, 3), (Coca, 1));

        var lineas = Reglas.LineasDeVenta(carrito, conTransferencia: true);

        Assert.Equal([(1, 5200m), (2, 5000m), (1, 1500m)], lineas.Select(l => (l.Cantidad, l.PrecioUnitario)));
        Assert.Equal(Reglas.TotalACobrar(carrito, conTransferencia: true), lineas.Sum(l => l.Subtotal));
        Assert.All(lineas.Take(2), l => Assert.Equal(4000, l.CostoUnitario));
    }

    [Fact]
    public void LineasDeVenta_UnaUnidad_NoSeSepara()
    {
        var lineas = Reglas.LineasDeVenta(Carrito((Atado, 1)), conTransferencia: true);

        Assert.Equal((1, 5200m), (Assert.Single(lineas).Cantidad, lineas[0].PrecioUnitario));
    }

    [Fact]
    public void LineasDeVenta_SinTransferencia_PrecioNormal()
    {
        var lineas = Reglas.LineasDeVenta(Carrito((Atado, 3)), conTransferencia: false);

        Assert.Equal((3, 5000m), (Assert.Single(lineas).Cantidad, lineas[0].PrecioUnitario));
    }

    [Fact]
    public void LineasDeVenta_DosRenglonesDelMismoRubro_RecargoSoloEnElPrimero()
    {
        var otroAtado = Producto.Restaurar(5, "779004", "Philip Morris x20", 4000, 4800, 10, 0, categoriaId: Cigarrillos);
        var carrito = Carrito((Atado, 1), (otroAtado, 1), (Tabaco, 2));

        var lineas = DosRubros.LineasDeVenta(carrito, conTransferencia: true);

        Assert.Equal([5200m, 4800m, 4300m, 4000m], lineas.Select(l => l.PrecioUnitario));
        Assert.Equal(carrito.Total + 500, lineas.Sum(l => l.Subtotal));
    }

    [Theory]
    [InlineData(499.99, false)]
    [InlineData(500, true)]
    [InlineData(2000, true)]
    public void MinimoParaTransferir(decimal transferido, bool permitido)
    {
        var cobro = Cobro.Combinado(3000, [new Pago(MedioDePago.TransferenciaQr, transferido)]);

        if (permitido)
            Reglas.ValidarTransferencia(cobro);
        else
            Assert.Throws<ReglaDeNegocioException>(() => Reglas.ValidarTransferencia(cobro));
    }

    [Fact]
    public void SinTransferencia_NoImportaElMinimo()
    {
        Reglas.ValidarTransferencia(Cobro.Crear(100, MedioDePago.Efectivo));
        Reglas.ValidarTransferencia(Cobro.Crear(100, MedioDePago.Debito));
    }
}
