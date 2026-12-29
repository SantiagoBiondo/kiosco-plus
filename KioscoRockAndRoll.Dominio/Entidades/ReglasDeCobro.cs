namespace KioscoRockAndRoll.Dominio.Entidades;

/// <summary>Un rubro (por ejemplo, Cigarrillos) que suma un recargo a la venta si se paga por transferencia.</summary>
/// <param name="CategoriaId">El rubro.</param>
/// <param name="Monto">Cuánto se suma, una sola vez por venta, si la venta tiene algún producto del rubro.</param>
public sealed record RecargoDeRubro(long CategoriaId, decimal Monto);

/// <summary>
/// Reglas del kiosco para cobrar por transferencia:
/// <list type="bullet">
/// <item>Si se paga por transferencia (aunque sea solo una parte), cada rubro con recargo que aparezca en la venta
/// suma su monto una sola vez, sin importar cuántos paquetes se lleven (por ejemplo, 3 atados de cigarrillos
/// suman $200, no $600). Los sueltos y los de precio al vender no cuentan.</item>
/// <item>Lo que se paga por transferencia no puede ser menos que un mínimo.</item>
/// </list>
/// </summary>
public sealed class ReglasDeCobro
{
    /// <param name="recargos">Los rubros con recargo (cada rubro una sola vez).</param>
    /// <param name="minimoTransferencia">Lo mínimo que se puede pagar por transferencia (0 = sin mínimo).</param>
    public ReglasDeCobro(IEnumerable<RecargoDeRubro> recargos, decimal minimoTransferencia)
    {
        var lista = recargos.ToList();
        if (lista.Any(r => r.Monto < 0) || minimoTransferencia < 0)
            throw new ReglaDeNegocioException("Los montos no pueden ser negativos.");
        if (lista.GroupBy(r => r.CategoriaId).Any(g => g.Count() > 1))
            throw new ReglaDeNegocioException("Ese rubro ya tiene recargo.");

        Recargos = lista.Where(r => r.Monto > 0).ToList();
        MinimoTransferencia = minimoTransferencia;
    }

    public static ReglasDeCobro Ninguna { get; } = new([], 0);

    public IReadOnlyList<RecargoDeRubro> Recargos { get; }
    public decimal MinimoTransferencia { get; }

    /// <summary>El recargo del rubro del producto (0 si no lleva: sueltos, precio al vender o rubros sin recargo).</summary>
    public decimal RecargoDe(Producto producto) => RecargoDelRubro(producto)?.Monto ?? 0;

    public bool LlevaRecargo(Producto producto) => RecargoDe(producto) > 0;

    private RecargoDeRubro? RecargoDelRubro(Producto producto) =>
        producto.SeVendeSuelto || producto.PrecioAlVender || producto.CategoriaId is not { } categoria
            ? null
            : Recargos.FirstOrDefault(r => r.CategoriaId == categoria);

    /// <summary>Los recargos que tocan en esta venta: uno por cada rubro con recargo que aparece en el carrito.</summary>
    public IReadOnlyList<RecargoDeRubro> RecargosDe(Carrito carrito) =>
        carrito.Items
            .Select(i => RecargoDelRubro(i.Producto))
            .OfType<RecargoDeRubro>()
            .Distinct()
            .ToList();

    /// <summary>Cuánto más se cobra si se paga (todo o una parte) por transferencia.</summary>
    public decimal RecargoPorTransferencia(Carrito carrito) => RecargosDe(carrito).Sum(r => r.Monto);

    /// <summary>El total a cobrar, según se pague algo por transferencia o no.</summary>
    public decimal TotalACobrar(Carrito carrito, bool conTransferencia) =>
        carrito.Total + (conTransferencia ? RecargoPorTransferencia(carrito) : 0);

    /// <summary>
    /// Los renglones de la venta. Con transferencia, el recargo de cada rubro se suma a una sola unidad:
    /// la primera del rubro en el carrito. Si ese renglón tiene varias unidades, se separa en dos
    /// (1 con recargo y el resto al precio normal), así el ticket y los reportes muestran lo que se cobró.
    /// </summary>
    public IReadOnlyList<LineaVenta> LineasDeVenta(Carrito carrito, bool conTransferencia)
    {
        var yaCobrados = new HashSet<long>();
        var lineas = new List<LineaVenta>();
        foreach (var item in carrito.Items)
        {
            var producto = item.Producto;
            var recargo = conTransferencia ? RecargoDelRubro(producto) : null;
            if (recargo is null || !yaCobrados.Add(recargo.CategoriaId))
            {
                lineas.Add(new LineaVenta(producto.Id, producto.Nombre, item.Cantidad, item.PrecioUnitario, item.CostoUnitario));
                continue;
            }

            lineas.Add(new LineaVenta(producto.Id, producto.Nombre, 1, item.PrecioUnitario + recargo.Monto, item.CostoUnitario));
            if (item.Cantidad > 1)
                lineas.Add(new LineaVenta(producto.Id, producto.Nombre, item.Cantidad - 1, item.PrecioUnitario, item.CostoUnitario));
        }
        return lineas;
    }

    public static decimal Transferido(IEnumerable<Pago> pagos) =>
        pagos.Where(p => p.Medio == MedioDePago.TransferenciaQr).Sum(p => p.Monto);

    public static bool UsaTransferencia(IEnumerable<Pago> pagos) => Transferido(pagos) > 0;

    /// <summary>Controla el mínimo para transferir.</summary>
    /// <exception cref="ReglaDeNegocioException">Si se transfiere menos que el mínimo.</exception>
    public void ValidarTransferencia(Cobro cobro)
    {
        var transferido = Transferido(cobro.Pagos);
        if (transferido > 0 && transferido < MinimoTransferencia)
            throw new ReglaDeNegocioException(
                $"Por transferencia se puede pagar desde {MinimoTransferencia:C0} (ahora son {transferido:C2}).");
    }

    /// <summary>Las mismas reglas (mismos rubros y montos, sin importar el orden, y mismo mínimo).</summary>
    public bool Iguales(ReglasDeCobro otras) =>
        MinimoTransferencia == otras.MinimoTransferencia
        && Recargos.OrderBy(r => r.CategoriaId).SequenceEqual(otras.Recargos.OrderBy(r => r.CategoriaId));
}
