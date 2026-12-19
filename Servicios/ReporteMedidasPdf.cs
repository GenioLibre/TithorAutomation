using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TithorAutomation.Modelos;

namespace TithorAutomation.Servicios
    {
    // Genera un PDF con el ancho y alto de cada pieza, agrupado por capa y molde.
    // Escribe el PDF a mano (Helvetica) para no depender de librerías externas.
    public class ReporteMedidasPdf
        {
        private const double AnchoPagina = 595;   // A4 en puntos
        private const double AltoPagina = 842;
        private const double Margen = 40;
        private const double MargenInferior = 50;
        private const double AltoFila = 18;

        // Columnas de la tabla (los números se alinean a la derecha).
        private const double ColumnaPieza = Margen + 12;
        private const double ColumnaAncho = 430;
        private const double ColumnaAlto = AnchoPagina - Margen - 12;

        // Colores de la marca (los mismos de la aplicación).
        private static readonly double[] Azul = { 44 / 255.0, 48 / 255.0, 82 / 255.0 };
        private static readonly double[] Amarillo = { 250 / 255.0, 216 / 255.0, 68 / 255.0 };
        private static readonly double[] Blanco = { 1, 1, 1 };
        private static readonly double[] GrisTexto = { 0.45, 0.46, 0.52 };
        private static readonly double[] GrisCabecera = { 0.92, 0.925, 0.95 };
        private static readonly double[] GrisCebra = { 0.97, 0.97, 0.98 };
        private static readonly double[] GrisLinea = { 0.85, 0.86, 0.9 };

        private static readonly Encoding Ansi = Encoding.GetEncoding(1252);

        private readonly List<StringBuilder> paginas = new List<StringBuilder>();
        private StringBuilder paginaActual;
        private double y;
        private string nombreProducto;

        public static void Generar(string rutaPdf, string nombreProducto, IList<Molde> moldes)
            {
            new ReporteMedidasPdf().Construir(rutaPdf, nombreProducto, moldes);
            }

        private void Construir(string rutaPdf, string producto, IList<Molde> moldes)
            {
            nombreProducto = string.IsNullOrWhiteSpace(producto) ? "Producto" : producto.Trim();
            NuevaPagina(true);

            string capaAnterior = null;
            string grupoAnterior = null;
            int fila = 0;
            int piezas = 0;

            List<Molde> lista = OrdenarPorCapa(moldes);

            for (int i = 0; i < lista.Count; i++)
                {
                Molde molde = lista[i];

                string capa = string.IsNullOrWhiteSpace(molde.Capa) ? "Sin capa" : molde.Capa.Trim();
                string grupo = string.IsNullOrWhiteSpace(molde.Grupo) ? "Sin grupo" : molde.Grupo.Trim();
                string pieza = string.IsNullOrWhiteSpace(molde.Pieza) ? molde.NombreObjeto : molde.Pieza;

                if (!string.Equals(capa, capaAnterior, StringComparison.OrdinalIgnoreCase))
                    {
                    // Título de capa + molde + cabecera + una fila deben caber juntos.
                    if (y - (38 + AltoGrupo(lista, i)) < MargenInferior)
                        NuevaPagina(false);

                    DibujarCapa(capa, false);
                    capaAnterior = capa;
                    grupoAnterior = null;
                    }

                if (!string.Equals(grupo, grupoAnterior, StringComparison.OrdinalIgnoreCase))
                    {
                    // Si el molde entero cabe en una página nueva, no se parte.
                    if (y - AltoGrupo(lista, i) < MargenInferior)
                        {
                        NuevaPagina(false);
                        DibujarCapa(capa, true);
                        }

                    DibujarGrupo(grupo);
                    grupoAnterior = grupo;
                    fila = 0;
                    }

                if (y - AltoFila < MargenInferior)
                    {
                    NuevaPagina(false);
                    DibujarCapa(capa, true);
                    DibujarGrupo(grupo);
                    fila = 0;
                    }

                DibujarFila(pieza, molde.AnchoCm, molde.AltoCm, fila++);
                piezas++;
                }

            if (piezas == 0)
                {
                y -= 30;
                Texto("No se encontraron piezas con medidas en el archivo Master.", Margen, y, 11, false, GrisTexto);
                }

            DibujarPies();
            GuardarPdf(rutaPdf);
            }

        // ---------- Bloques del diseño ----------

        private void NuevaPagina(bool primera)
            {
            paginaActual = new StringBuilder();
            paginas.Add(paginaActual);

            if (primera)
                {
                // Cabecera grande con el nombre del producto.
                Rect(0, AltoPagina - 96, AnchoPagina, 96, Azul);
                Rect(0, AltoPagina - 100, AnchoPagina, 4, Amarillo);
                Texto("MEDIDAS DE MOLDES", Margen, AltoPagina - 38, 9, true, Amarillo);
                Texto(nombreProducto, Margen, AltoPagina - 70, 24, true, Blanco);

                string fecha = DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                TextoDerecha(fecha, AnchoPagina - Margen, AltoPagina - 38, 9, false, Blanco);

                y = AltoPagina - 116;
                }
            else
                {
                // Cabecera fina en las páginas siguientes.
                Rect(0, AltoPagina - 34, AnchoPagina, 34, Azul);
                Rect(0, AltoPagina - 36, AnchoPagina, 2, Amarillo);
                Texto(nombreProducto, Margen, AltoPagina - 22, 11, true, Blanco);
                TextoDerecha("MEDIDAS DE MOLDES", AnchoPagina - Margen, AltoPagina - 22, 8, true, Amarillo);

                y = AltoPagina - 46;
                }
            }

        private void DibujarCapa(string capa, bool continuacion)
            {
            y -= 14;
            Rect(Margen, y - 24, AnchoPagina - Margen * 2, 24, Azul);
            Rect(Margen, y - 24, 5, 24, Amarillo);

            string titulo = capa.ToUpper(CultureInfo.CurrentCulture) + (continuacion ? "  (continuación)" : string.Empty);
            Texto(titulo, Margen + 16, y - 16, 11, true, Blanco);

            y -= 24;
            }

        private void DibujarGrupo(string grupo)
            {
            y -= 8;
            Texto(grupo, Margen + 4, y - 11, 11, true, Azul);
            y -= 16;

            // Cabecera de la tabla.
            Rect(Margen, y - AltoFila, AnchoPagina - Margen * 2, AltoFila, GrisCabecera);
            Texto("PIEZA", ColumnaPieza, y - 12, 8, true, GrisTexto);
            TextoDerecha("ANCHO", ColumnaAncho, y - 12, 8, true, GrisTexto);
            TextoDerecha("ALTO", ColumnaAlto, y - 12, 8, true, GrisTexto);
            y -= AltoFila;
            }

        private void DibujarFila(string pieza, double ancho, double alto, int indice)
            {
            if (indice % 2 == 1)
                Rect(Margen, y - AltoFila, AnchoPagina - Margen * 2, AltoFila, GrisCebra);

            Texto(pieza ?? string.Empty, ColumnaPieza, y - 12.5, 10, false, Azul);
            TextoDerecha(Cm(ancho), ColumnaAncho, y - 12.5, 10, false, Azul);
            TextoDerecha(Cm(alto), ColumnaAlto, y - 12.5, 10, false, Azul);

            y -= AltoFila;
            Linea(Margen, y, AnchoPagina - Margen, y, GrisLinea);
            }

        private void DibujarPies()
            {
            for (int i = 0; i < paginas.Count; i++)
                {
                paginaActual = paginas[i];
                Linea(Margen, 34, AnchoPagina - Margen, 34, GrisLinea);
                Texto("Tithor Automation", Margen, 22, 8, false, GrisTexto);
                TextoDerecha("Página " + (i + 1) + " de " + paginas.Count, AnchoPagina - Margen, 22, 8, false, GrisTexto);
                }
            }

        // ---------- Datos ----------

        // Alto del título del molde + cabecera + todas sus filas (máximo una página).
        private static double AltoGrupo(List<Molde> lista, int inicio)
            {
            int filas = 0;

            for (int i = inicio; i < lista.Count; i++)
                {
                if (!string.Equals(lista[i].Capa, lista[inicio].Capa, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(lista[i].Grupo, lista[inicio].Grupo, StringComparison.OrdinalIgnoreCase))
                    break;

                filas++;
                }

            double alto = 24 + AltoFila * (filas + 1);
            double maximo = AltoPagina - 46 - MargenInferior - 38;

            return Math.Min(alto, maximo);
            }

        // Junta las piezas de la misma capa aunque estén en varias páginas,
        // respetando el orden en que aparecen.
        private static List<Molde> OrdenarPorCapa(IList<Molde> moldes)
            {
            List<string> orden = new List<string>();
            Dictionary<string, List<Molde>> porCapa =
                new Dictionary<string, List<Molde>>(StringComparer.OrdinalIgnoreCase);

            foreach (Molde molde in moldes)
                {
                if (molde == null || molde.AnchoCm <= 0 || molde.AltoCm <= 0)
                    continue;

                string capa = (molde.Capa ?? string.Empty).Trim();

                if (!porCapa.ContainsKey(capa))
                    {
                    porCapa.Add(capa, new List<Molde>());
                    orden.Add(capa);
                    }

                porCapa[capa].Add(molde);
                }

            List<Molde> resultado = new List<Molde>();

            foreach (string capa in orden)
                resultado.AddRange(porCapa[capa]);

            return resultado;
            }

        private static string Cm(double valor)
            {
            return valor.ToString("0.0", CultureInfo.CurrentCulture) + " cm";
            }

        // ---------- Primitivas PDF ----------

        private void Rect(double x, double yBase, double ancho, double alto, double[] color)
            {
            paginaActual.Append(Color(color)).Append(" rg ")
                .Append(Num(x)).Append(' ').Append(Num(yBase)).Append(' ')
                .Append(Num(ancho)).Append(' ').Append(Num(alto)).Append(" re f\n");
            }

        private void Linea(double x1, double y1, double x2, double y2, double[] color)
            {
            paginaActual.Append(Color(color)).Append(" RG 0.5 w ")
                .Append(Num(x1)).Append(' ').Append(Num(y1)).Append(" m ")
                .Append(Num(x2)).Append(' ').Append(Num(y2)).Append(" l S\n");
            }

        private void Texto(string texto, double x, double yBase, double tamano, bool negrita, double[] color)
            {
            paginaActual.Append("BT ").Append(Color(color)).Append(" rg /")
                .Append(negrita ? "F2 " : "F1 ")
                .Append(Num(tamano)).Append(" Tf ")
                .Append(Num(x)).Append(' ').Append(Num(yBase)).Append(" Td (")
                .Append(Escapar(texto ?? string.Empty))
                .Append(") Tj ET\n");
            }

        private void TextoDerecha(string texto, double xDerecha, double yBase, double tamano, bool negrita, double[] color)
            {
            Texto(texto, xDerecha - AnchoTexto(texto, tamano, negrita), yBase, tamano, negrita, color);
            }

        // Anchos de Helvetica (1/1000 de em) para los caracteres 32..126.
        private static readonly int[] AnchosHelvetica =
            {
            278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
            556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
            1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
            667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
            333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
            556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
            };

        private static double AnchoTexto(string texto, double tamano, bool negrita)
            {
            double total = 0;

            foreach (char c in texto ?? string.Empty)
                {
                int indice = c - 32;
                total += indice >= 0 && indice < AnchosHelvetica.Length ? AnchosHelvetica[indice] : 556;
                }

            // La negrita es algo más ancha; basta una aproximación para alinear a la derecha.
            return total * tamano / 1000.0 * (negrita ? 1.08 : 1.0);
            }

        private static string Color(double[] color)
            {
            return Num(color[0]) + " " + Num(color[1]) + " " + Num(color[2]);
            }

        private static string Num(double valor)
            {
            return valor.ToString("0.###", CultureInfo.InvariantCulture);
            }

        private static string Escapar(string texto)
            {
            return texto.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)")
                .Replace("\r", " ").Replace("\n", " ");
            }

        private void GuardarPdf(string rutaPdf)
            {
            // Objetos: 1 catálogo, 2 páginas, 3 Helvetica, 4 Helvetica-Bold,
            // luego por cada página: objeto página + objeto contenido.
            List<byte[]> objetos = new List<byte[]>();
            int cantidad = paginas.Count;

            StringBuilder kids = new StringBuilder();
            for (int i = 0; i < cantidad; i++)
                kids.Append(5 + i * 2).Append(" 0 R ");

            objetos.Add(Ansi.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"));
            objetos.Add(Ansi.GetBytes("<< /Type /Pages /Kids [" + kids + "] /Count " + cantidad + " >>"));
            objetos.Add(Ansi.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
            objetos.Add(Ansi.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));

            for (int i = 0; i < cantidad; i++)
                {
                int numeroContenido = 6 + i * 2;

                objetos.Add(Ansi.GetBytes(
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + Num(AnchoPagina) + " " + Num(AltoPagina) + "]" +
                    " /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >>" +
                    " /Contents " + numeroContenido + " 0 R >>"));

                byte[] contenido = Ansi.GetBytes(paginas[i].ToString());

                using (MemoryStream flujo = new MemoryStream())
                    {
                    byte[] cabecera = Ansi.GetBytes("<< /Length " + contenido.Length + " >>\nstream\n");
                    byte[] pie = Ansi.GetBytes("\nendstream");
                    flujo.Write(cabecera, 0, cabecera.Length);
                    flujo.Write(contenido, 0, contenido.Length);
                    flujo.Write(pie, 0, pie.Length);
                    objetos.Add(flujo.ToArray());
                    }
                }

            using (FileStream archivo = new FileStream(rutaPdf, FileMode.Create, FileAccess.Write))
                {
                List<long> posiciones = new List<long>();

                EscribirBytes(archivo, "%PDF-1.4\n");

                for (int i = 0; i < objetos.Count; i++)
                    {
                    posiciones.Add(archivo.Position);
                    EscribirBytes(archivo, (i + 1) + " 0 obj\n");
                    archivo.Write(objetos[i], 0, objetos[i].Length);
                    EscribirBytes(archivo, "\nendobj\n");
                    }

                long inicioXref = archivo.Position;

                StringBuilder xref = new StringBuilder();
                xref.Append("xref\n0 ").Append(objetos.Count + 1).Append('\n');
                xref.Append("0000000000 65535 f \n");

                foreach (long posicion in posiciones)
                    xref.Append(posicion.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");

                xref.Append("trailer\n<< /Size ").Append(objetos.Count + 1).Append(" /Root 1 0 R >>\n");
                xref.Append("startxref\n").Append(inicioXref).Append("\n%%EOF\n");

                EscribirBytes(archivo, xref.ToString());
                }
            }

        private static void EscribirBytes(Stream flujo, string texto)
            {
            byte[] bytes = Ansi.GetBytes(texto);
            flujo.Write(bytes, 0, bytes.Length);
            }
        }
    }
