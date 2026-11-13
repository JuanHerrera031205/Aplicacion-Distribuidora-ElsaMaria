using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Arma los documentos para imprimir. Son para papel: fondo blanco y texto negro (no el tema oscuro).
    // Cada método devuelve un documento nuevo: la vista previa y la impresora necesitan uno cada una.
    public static class DocumentosImpresos
    {
        // Hoja A4 en unidades de pantalla (1/96 de pulgada)
        public const double AnchoA4 = 793.7;
        public const double AltoA4 = 1122.5;
        public const double Margen = 48;

        // Congelados: se crean una sola vez y se pueden usar desde cualquier hilo (si no, un documento armado
        // en otro hilo, como la impresión o las pruebas, falla con "pertenece a un subproceso diferente")
        private static readonly Brush Negro = Brushes.Black;
        private static readonly Brush Gris = Congelado(Color.FromRgb(0x55, 0x55, 0x55));
        private static readonly Brush Linea = Congelado(Color.FromRgb(0xBB, 0xBB, 0xBB));
        private static readonly Brush FondoEncabezado = Congelado(Color.FromRgb(0xEE, 0xEE, 0xEE));

        private static Brush Congelado(Color color)
        {
            var pincel = new SolidColorBrush(color);
            pincel.Freeze();
            return pincel;
        }

        // ---------- Comprobante del pedido ----------

        public static FlowDocument Comprobante(ComprobantePedido pedido, DatosNegocio negocio)
        {
            var doc = Nuevo();
            Encabezado(doc, negocio, $"Comprobante de pedido N° {pedido.Id}", $"Fecha: {pedido.Fecha:dd/MM/yyyy HH:mm}");

            doc.Blocks.Add(Datos(
                ("Cliente", pedido.Cliente), ("DNI", pedido.Dni),
                ("Dirección", pedido.Direccion), ("Teléfono", pedido.Telefono),
                ("Entrega", $"{pedido.TipoEntrega} · {pedido.FechaEntrega:dd/MM/yyyy}"), ("Tipo de cliente", pedido.FormaDePago),
                ("Estado", pedido.Estado), ("Vendedor", pedido.Vendedor)));

            doc.Blocks.Add(Tabla(
                new[] { Col("Cant.", 50, TextAlignment.Right), Col("Producto"), Col("Precio unit.", 110, TextAlignment.Right),
                        Col("Subtotal", 110, TextAlignment.Right) },
                pedido.Lineas.Select(l => new[] { l.Cantidad.ToString(), l.Producto, $"{l.PrecioUnitario:C}", $"{l.Subtotal:C}" })));

            doc.Blocks.Add(Totales(
                ("Total", $"{pedido.Total:C}", true),
                ("Pagado", $"{pedido.Cobrado:C}", false),
                ("Falta pagar", $"{pedido.Falta:C}", pedido.Falta > 0)));

            if (pedido.Pagos.Count > 0)
            {
                doc.Blocks.Add(Subtitulo("Pagos"));
                doc.Blocks.Add(Tabla(
                    new[] { Col("Fecha", 140), Col("Método"), Col("Importe", 110, TextAlignment.Right) },
                    pedido.Pagos.Select(p => new[]
                    {
                        p.Fecha.ToString("dd/MM/yyyy HH:mm"),
                        TextoPantalla.Mostrar(p.Metodo) + (p.Anulado ? " (anulado: se devolvió)" : ""),
                        $"{p.Importe:C}"
                    })));
            }

            doc.Blocks.Add(Firma("Recibí conforme"));
            doc.Blocks.Add(Nota("Documento no válido como factura."));
            return doc;
        }

        // ---------- Hoja de reparto ----------

        public static FlowDocument HojaDeReparto(List<ParadaReparto> paradas, DateTime fecha, DatosNegocio negocio)
        {
            var doc = Nuevo();
            doc.FontSize = 11;
            Encabezado(doc, negocio, "Hoja de reparto",
                $"Fecha: {fecha:dd/MM/yyyy HH:mm} · {paradas.Count} pedido(s) en distribución");

            doc.Blocks.Add(Datos(("Repartidor", ""), ("Vehículo", "")));

            doc.Blocks.Add(Tabla(
                new[] { Col("N°", 40), Col("Cliente / dirección / teléfono", 2), Col("Productos", 2),
                        Col("A cobrar", 85, TextAlignment.Right), Col("Recibido (firma)", 110) },
                paradas.Select(p => new[]
                {
                    p.PedidoId.ToString(),
                    $"{p.Cliente}\n{p.Direccion}\nTel: {p.Telefono}",
                    p.Productos,
                    p.CuentaCorriente ? "Cuenta\ncorriente" : p.ACobrar > 0 ? $"{p.ACobrar:C}" : "Pagado",
                    ""
                })));

            doc.Blocks.Add(Totales(
                ("Total a cobrar", $"{paradas.Sum(p => p.ACobrar):C}", true),
                ("Pedidos", paradas.Count.ToString(), false)));

            doc.Blocks.Add(Firma("Rendición: efectivo entregado $ ____________"));
            return doc;
        }

        // ---------- Caja del día ----------

        public static FlowDocument Caja(CajaDelDia caja, DatosNegocio negocio)
        {
            var doc = Nuevo();
            Encabezado(doc, negocio, "Caja del día", $"{caja.Dia:dddd dd/MM/yyyy} · generado el {DateTime.Now:dd/MM/yyyy HH:mm}");

            doc.Blocks.Add(Tabla(
                new[] { Col("Método"), Col("Cobrado", 105, TextAlignment.Right), Col("Devuelto", 105, TextAlignment.Right),
                        Col("Gastos", 105, TextAlignment.Right), Col("Total", 105, TextAlignment.Right) },
                CajaDelDia.Metodos.Select(m => new[] { m, $"{caja.Cobrado(m):C}", $"{caja.Devuelto(m):C}", $"{caja.Gastado(m):C}", $"{caja.Saldo(m):C}" })
                    .Append(new[] { "Total del día", $"{caja.Cobrado():C}", $"{caja.Devuelto():C}", $"{caja.Gastado():C}", $"{caja.Saldo():C}" })));

            doc.Blocks.Add(Subtitulo("Movimientos"));
            if (caja.Movimientos.Count == 0)
                doc.Blocks.Add(Nota("No hubo cobros, devoluciones ni gastos este día."));
            else
                doc.Blocks.Add(Tabla(
                    new[] { Col("Hora", 55), Col("Movimiento", 90), Col("Pedido", 60, TextAlignment.Right), Col("Cliente / detalle"),
                            Col("Método", 100), Col("Importe", 100, TextAlignment.Right) },
                    caja.Movimientos.Select(m => new[]
                    {
                        m.Hora.ToString("HH:mm"), m.Tipo, m.PedidoId?.ToString() ?? "", m.Cliente,
                        TextoPantalla.Mostrar(m.Metodo), $"{m.Importe:C}"
                    })));

            // Arqueo: lo que hay en la caja contra lo que dice el sistema (a mano si todavía no se cerró)
            doc.Blocks.Add(Subtitulo("Arqueo de efectivo"));
            doc.Blocks.Add(Datos(
                ("Efectivo al abrir", $"{caja.EfectivoInicial:C}"),
                ("Efectivo según el sistema", $"{caja.EfectivoEsperado:C}"),
                ("Efectivo contado", caja.Cerrada ? $"{caja.Apertura.EfectivoContado:C}" : "$ ____________"),
                ("Diferencia", caja.Diferencia is decimal d ? $"{d:C}" : "$ ____________"),
                ("Observaciones", caja.Apertura?.Observacion ?? "")));
            doc.Blocks.Add(Firma("Firma del responsable"));
            return doc;
        }

        // ---------- Piezas comunes ----------

        private static FlowDocument Nuevo() => new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Negro,
            Background = Brushes.White,
            PageWidth = AnchoA4,
            PageHeight = AltoA4,
            PagePadding = new Thickness(Margen),
            // Una sola columna, a todo el ancho (con infinito, las columnas proporcionales de las tablas quedan en cero)
            ColumnWidth = AnchoA4
        };

        private static void Encabezado(FlowDocument doc, DatosNegocio negocio, string titulo, string subtitulo)
        {
            var datos = string.Join(" · ", new[] { negocio.Direccion, string.IsNullOrWhiteSpace(negocio.Telefono) ? null : $"Tel: {negocio.Telefono}" }
                .Where(t => !string.IsNullOrWhiteSpace(t)));

            var negocioParrafo = new Paragraph(new Bold(new Run(negocio.Nombre))) { FontSize = 18, Margin = new Thickness(0) };
            if (datos.Length > 0)
            {
                negocioParrafo.Inlines.Add(new LineBreak());
                negocioParrafo.Inlines.Add(new Run(datos) { FontSize = 11, Foreground = Gris });
            }
            doc.Blocks.Add(negocioParrafo);

            doc.Blocks.Add(new Paragraph
            {
                Margin = new Thickness(0, 12, 0, 12),
                Padding = new Thickness(0, 8, 0, 8),
                BorderBrush = Negro,
                BorderThickness = new Thickness(0, 1, 0, 1),
                Inlines =
                {
                    new Bold(new Run(titulo)) { FontSize = 16 },
                    new LineBreak(),
                    new Run(subtitulo) { Foreground = Gris }
                }
            });
        }

        private static Paragraph Subtitulo(string texto) =>
            new Paragraph(new Bold(new Run(texto))) { FontSize = 14, Margin = new Thickness(0, 16, 0, 6) };

        private static Paragraph Nota(string texto) =>
            new Paragraph(new Run(texto)) { Foreground = Gris, FontSize = 10, Margin = new Thickness(0, 12, 0, 0) };

        // Pares "Etiqueta: valor" en dos columnas
        private static Table Datos(params (string Etiqueta, string Valor)[] datos)
        {
            var tabla = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 12) };
            AgregarColumnas(tabla, new GridLength(150), Resto(1), new GridLength(110), Resto(1));

            var grupo = new TableRowGroup();
            for (int i = 0; i < datos.Length; i += 2)
            {
                var fila = new TableRow();
                foreach (var (etiqueta, valor) in datos.Skip(i).Take(2))
                {
                    fila.Cells.Add(Celda(etiqueta + ":", TextAlignment.Left, Gris));
                    fila.Cells.Add(Celda(string.IsNullOrWhiteSpace(valor) ? "________________" : valor, TextAlignment.Left));
                }
                grupo.Rows.Add(fila);
            }
            tabla.RowGroups.Add(grupo);
            return tabla;
        }

        private record Columna(string Titulo, GridLength Ancho, TextAlignment Alineacion);

        // ancho: hasta 5 es proporcional (1 = una parte del espacio que sobra); más de 5, en píxeles fijos
        private static Columna Col(string titulo, double ancho = 1, TextAlignment alineacion = TextAlignment.Left) =>
            new Columna(titulo, ancho <= 5 ? Resto(ancho) : new GridLength(ancho), alineacion);

        private static GridLength Resto(double partes) => new GridLength(partes, GridUnitType.Star);

        // Las tablas de WPF dibujan mal la mezcla de anchos fijos y proporcionales (una columna se queda con
        // todo el ancho y otra en cero). Por eso los proporcionales se pasan a píxeles fijos, repartiendo lo
        // que sobra del ancho útil de una hoja A4 (que también entra en una hoja Carta).
        private static void AgregarColumnas(Table tabla, params GridLength[] anchos)
        {
            double disponible = AnchoA4 - 2 * Margen;
            double fijos = anchos.Where(a => !a.IsStar).Sum(a => a.Value);
            double partes = anchos.Where(a => a.IsStar).Sum(a => a.Value);
            double sobrante = Math.Max(0, disponible - fijos);

            foreach (var ancho in anchos)
            {
                double pixeles = ancho.IsStar ? sobrante * ancho.Value / partes : ancho.Value;
                tabla.Columns.Add(new TableColumn { Width = new GridLength(Math.Floor(pixeles)) });
            }
        }

        private static Table Tabla(Columna[] columnas, IEnumerable<string[]> filas)
        {
            var tabla = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 8) };
            AgregarColumnas(tabla, columnas.Select(c => c.Ancho).ToArray());

            var encabezado = new TableRowGroup { Background = FondoEncabezado, FontWeight = FontWeights.Bold };
            var filaEncabezado = new TableRow();
            foreach (var columna in columnas)
                filaEncabezado.Cells.Add(Celda(columna.Titulo, columna.Alineacion, borde: Negro));
            encabezado.Rows.Add(filaEncabezado);
            tabla.RowGroups.Add(encabezado);

            var cuerpo = new TableRowGroup();
            foreach (var valores in filas)
            {
                var fila = new TableRow();
                for (int i = 0; i < columnas.Length; i++)
                    fila.Cells.Add(Celda(valores[i], columnas[i].Alineacion, borde: Linea));
                cuerpo.Rows.Add(fila);
            }
            tabla.RowGroups.Add(cuerpo);
            return tabla;
        }

        private static TableCell Celda(string texto, TextAlignment alineacion, Brush color = null, Brush borde = null)
        {
            var parrafo = new Paragraph { Margin = new Thickness(0), TextAlignment = alineacion };
            var lineas = (texto ?? "").Split('\n');
            for (int i = 0; i < lineas.Length; i++)
            {
                if (i > 0)
                    parrafo.Inlines.Add(new LineBreak());
                parrafo.Inlines.Add(new Run(lineas[i]) { Foreground = i == 0 ? color ?? Negro : Gris });
            }

            return new TableCell(parrafo)
            {
                Padding = new Thickness(5, 4, 5, 4),
                BorderBrush = borde,
                BorderThickness = borde != null ? new Thickness(0, 0, 0, 1) : new Thickness(0)
            };
        }

        // Totales alineados a la derecha; los destacados, en negrita
        private static Table Totales(params (string Etiqueta, string Valor, bool Destacado)[] totales)
        {
            var tabla = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 8) };
            AgregarColumnas(tabla, Resto(1), new GridLength(140));
            var grupo = new TableRowGroup();
            foreach (var (etiqueta, valor, destacado) in totales)
            {
                var fila = new TableRow { FontWeight = destacado ? FontWeights.Bold : FontWeights.Normal, FontSize = destacado ? 14 : 12 };
                fila.Cells.Add(Celda(etiqueta, TextAlignment.Right));
                fila.Cells.Add(Celda(valor, TextAlignment.Right));
                grupo.Rows.Add(fila);
            }
            tabla.RowGroups.Add(grupo);
            return tabla;
        }

        private static Paragraph Firma(string texto) => new Paragraph
        {
            Margin = new Thickness(0, 50, 0, 0),
            Inlines = { new Run("______________________________"), new LineBreak(), new Run(texto) { Foreground = Gris } }
        };
    }
}
