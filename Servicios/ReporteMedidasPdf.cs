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

        // Columnas de la tabla.
        private const double ColumnaPieza = Margen + 12;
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

        private const double AnchoColumnaPieza = 140;
        private const int TallasPorTabla = 6;

        private static readonly double[] Rojo = { 0.78, 0.2, 0.2 };
        private static readonly double[] RojoClaro = { 0.99, 0.93, 0.93 };

        // Una fila de la tabla: una pieza con su medida en cada talla.
        private class FilaPieza
            {
            public string Pieza;
            public Dictionary<string, Molde> PorTalla =
                new Dictionary<string, Molde>(StringComparer.OrdinalIgnoreCase);
            }

        private class BloqueCapa
            {
            public string Capa;
            public List<string> Tallas = new List<string>();
            public List<FilaPieza> Filas = new List<FilaPieza>();
            }

        private void Construir(string rutaPdf, string producto, IList<Molde> moldes)
            {
            nombreProducto = string.IsNullOrWhiteSpace(producto) ? "Producto" : producto.Trim();
            NuevaPagina(true);

            List<Molde> problemas = new List<Molde>();
            List<BloqueCapa> bloques = AgruparPorCapa(moldes, problemas);

            foreach (BloqueCapa bloque in bloques)
                {
                // Si hay muchas tallas, se reparten en tablas del mismo tamaño.
                int tablas = (bloque.Tallas.Count + TallasPorTabla - 1) / TallasPorTabla;
                int porTabla = (bloque.Tallas.Count + tablas - 1) / Math.Max(tablas, 1);

                for (int inicio = 0; inicio < bloque.Tallas.Count; inicio += porTabla)
                    {
                    List<string> tallas = bloque.Tallas.GetRange(
                        inicio,
                        Math.Min(porTabla, bloque.Tallas.Count - inicio)
                    );

                    DibujarTabla(bloque, tallas, inicio > 0);
                    }
                }

            if (bloques.Count == 0)
                {
                y -= 30;
                Texto("No se encontraron piezas con medidas en el archivo Master.", Margen, y, 11, false, GrisTexto);
                }

            if (problemas.Count > 0)
                DibujarProblemas(problemas);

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
                TextoDerecha("Ancho x alto en cm", AnchoPagina - Margen, AltoPagina - 70, 9, false, Amarillo);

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

        private void DibujarCapa(string capa, bool continuacion, double[] color)
            {
            y -= 14;
            Rect(Margen, y - 24, AnchoPagina - Margen * 2, 24, color);
            Rect(Margen, y - 24, 5, 24, Amarillo);

            string titulo = capa.ToUpper(CultureInfo.CurrentCulture) + (continuacion ? "  (continuación)" : string.Empty);
            Texto(titulo, Margen + 16, y - 16, 11, true, Blanco);

            y -= 24;
            }

        // Tabla de una capa: filas = piezas, columnas = tallas.
        // masTallas: segunda tabla de la misma capa (va debajo, sin repetir el título).
        private void DibujarTabla(BloqueCapa bloque, List<string> tallas, bool masTallas)
            {
            double altoTabla = 6 + AltoFila * (bloque.Filas.Count + 1);
            double maximo = AltoPagina - 46 - MargenInferior - 38;
            double titulo = masTallas ? 10 : 38;

            // Si la tabla entera cabe en una página nueva, no se parte.
            if (y - (titulo + Math.Min(altoTabla, maximo)) < MargenInferior)
                {
                NuevaPagina(false);
                DibujarCapa(bloque.Capa, masTallas, Azul);
                }
            else if (masTallas)
                {
                y -= 10;
                }
            else
                {
                DibujarCapa(bloque.Capa, false, Azul);
                }

            DibujarCabeceraTabla(tallas);

            for (int i = 0; i < bloque.Filas.Count; i++)
                {
                if (y - AltoFila < MargenInferior)
                    {
                    NuevaPagina(false);
                    DibujarCapa(bloque.Capa, true, Azul);
                    DibujarCabeceraTabla(tallas);
                    }

                DibujarFilaPieza(bloque.Filas[i], tallas, i);
                }
            }

        private static double AnchoColumnaTalla(int cantidad)
            {
            double disponible = AnchoPagina - Margen * 2 - AnchoColumnaPieza - 12;
            return disponible / Math.Max(cantidad, 1);
            }

        private void DibujarCabeceraTabla(List<string> tallas)
            {
            y -= 6;
            Rect(Margen, y - AltoFila, AnchoPagina - Margen * 2, AltoFila, GrisCabecera);
            Texto("PIEZA", ColumnaPieza, y - 12, 8, true, GrisTexto);

            double ancho = AnchoColumnaTalla(tallas.Count);

            for (int i = 0; i < tallas.Count; i++)
                {
                double derecha = Margen + AnchoColumnaPieza + ancho * (i + 1);
                TextoDerecha(tallas[i], derecha, y - 12, 9, true, Azul);
                }

            y -= AltoFila;
            }

        private void DibujarFilaPieza(FilaPieza fila, List<string> tallas, int indice)
            {
            if (indice % 2 == 1)
                Rect(Margen, y - AltoFila, AnchoPagina - Margen * 2, AltoFila, GrisCebra);

            Texto(Recortar(fila.Pieza, AnchoColumnaPieza - 16, 10), ColumnaPieza, y - 12.5, 10, false, Azul);

            double ancho = AnchoColumnaTalla(tallas.Count);

            for (int i = 0; i < tallas.Count; i++)
                {
                Molde molde;
                string valor = fila.PorTalla.TryGetValue(tallas[i], out molde)
                    ? Medida(molde.AnchoCm) + " x " + Medida(molde.AltoCm)
                    : "–";

                double derecha = Margen + AnchoColumnaPieza + ancho * (i + 1);
                TextoDerecha(valor, derecha, y - 12.5, 9, false, Azul);
                }

            y -= AltoFila;
            Linea(Margen, y, AnchoPagina - Margen, y, GrisLinea);
            }

        // Piezas sin nombre, duplicadas o sin medida: se listan al final en rojo.
        private void DibujarProblemas(List<Molde> problemas)
            {
            if (y - (38 + AltoFila * 2) < MargenInferior)
                NuevaPagina(false);

            DibujarCapa("Piezas con problemas (" + problemas.Count + ")", false, Rojo);

            foreach (Molde molde in problemas)
                {
                if (y - AltoFila * 2 < MargenInferior)
                    {
                    NuevaPagina(false);
                    DibujarCapa("Piezas con problemas", true, Rojo);
                    }

                string nombre = string.IsNullOrWhiteSpace(molde.NombreObjeto) ? "(sin nombre)" : molde.NombreObjeto;
                string lugar = (molde.Capa ?? string.Empty) +
                               (string.IsNullOrWhiteSpace(molde.Grupo) ? string.Empty : " / " + molde.Grupo);
                bool sinMedida = molde.Estado != "Inválido" && molde.Estado != "Duplicado";
                string motivo = sinMedida || string.IsNullOrWhiteSpace(molde.Observacion)
                    ? (sinMedida ? "No se pudo medir la pieza en CorelDRAW." : molde.Estado)
                    : molde.Observacion;

                Rect(Margen, y - AltoFila * 2, AnchoPagina - Margen * 2, AltoFila * 2, RojoClaro);
                Texto(Recortar(nombre, 200, 10), ColumnaPieza, y - 12.5, 10, true, Rojo);
                TextoDerecha(Recortar(lugar, 260, 9), ColumnaAlto, y - 12.5, 9, false, Rojo);
                Texto(Recortar(motivo, AnchoPagina - Margen * 2 - 24, 9), ColumnaPieza, y - 28, 9, false, Rojo);

                y -= AltoFila * 2;
                Linea(Margen, y, AnchoPagina - Margen, y, Blanco);
                }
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

        // Junta las piezas por capa (aunque estén en varias páginas) y por talla.
        private static List<BloqueCapa> AgruparPorCapa(IList<Molde> moldes, List<Molde> problemas)
            {
            List<BloqueCapa> bloques = new List<BloqueCapa>();
            Dictionary<string, BloqueCapa> porCapa =
                new Dictionary<string, BloqueCapa>(StringComparer.OrdinalIgnoreCase);

            foreach (Molde molde in moldes ?? new List<Molde>())
                {
                if (molde == null)
                    continue;

                if (molde.Estado == "Inválido" || molde.Estado == "Duplicado")
                    {
                    problemas.Add(molde);
                    continue;
                    }

                if (molde.AnchoCm <= 0 || molde.AltoCm <= 0)
                    {
                    problemas.Add(molde);
                    continue;
                    }

                string capa = string.IsNullOrWhiteSpace(molde.Capa) ? "Sin capa" : molde.Capa.Trim();
                string talla = TallaDe(molde);
                string pieza = string.IsNullOrWhiteSpace(molde.Pieza) ? molde.NombreObjeto : molde.Pieza.Trim();

                BloqueCapa bloque;
                if (!porCapa.TryGetValue(capa, out bloque))
                    {
                    bloque = new BloqueCapa { Capa = capa };
                    porCapa.Add(capa, bloque);
                    bloques.Add(bloque);
                    }

                if (!bloque.Tallas.Exists(t => string.Equals(t, talla, StringComparison.OrdinalIgnoreCase)))
                    bloque.Tallas.Add(talla);

                // Si la pieza ya tiene esa talla (dos grupos iguales), va en otra fila.
                FilaPieza fila = bloque.Filas.Find(f =>
                    string.Equals(f.Pieza, pieza, StringComparison.OrdinalIgnoreCase) &&
                    !f.PorTalla.ContainsKey(talla));

                if (fila == null)
                    {
                    int repetidas = bloque.Filas.FindAll(f =>
                        string.Equals(f.Pieza, pieza, StringComparison.OrdinalIgnoreCase) ||
                        f.Pieza.StartsWith(pieza + " (", StringComparison.OrdinalIgnoreCase)).Count;

                    fila = new FilaPieza { Pieza = repetidas == 0 ? pieza : pieza + " (" + (repetidas + 1) + ")" };
                    bloque.Filas.Add(fila);
                    }

                fila.PorTalla[talla] = molde;
                }

            foreach (BloqueCapa bloque in bloques)
                OrdenarTallas(bloque.Tallas);

            return bloques;
            }

        private static string TallaDe(Molde molde)
            {
            if (!string.IsNullOrWhiteSpace(molde.Talla))
                return molde.Talla.Trim().ToUpperInvariant();

            return string.IsNullOrWhiteSpace(molde.Grupo) ? "-" : molde.Grupo.Trim();
            }

        private static readonly string[] OrdenLetras =
            { "XXS", "XS", "S", "M", "L", "XL", "2XL", "3XL", "4XL", "5XL", "6XL" };

        // Tallas numéricas primero (2, 4, 6...), luego XS, S, M, L, XL, 2XL...
        // y al final las desconocidas en el orden en que aparecen.
        private static void OrdenarTallas(List<string> tallas)
            {
            List<string> original = new List<string>(tallas);

            tallas.Sort((a, b) =>
                {
                int grupoA, grupoB;
                double valorA = ValorTalla(a, original, out grupoA);
                double valorB = ValorTalla(b, original, out grupoB);

                return grupoA != grupoB ? grupoA.CompareTo(grupoB) : valorA.CompareTo(valorB);
                });
            }

        private static double ValorTalla(string talla, List<string> original, out int grupo)
            {
            double numero;
            if (double.TryParse(talla, NumberStyles.Number, CultureInfo.InvariantCulture, out numero))
                {
                grupo = 0;
                return numero;
                }

            string normal = talla.ToUpperInvariant()
                .Replace("XXXXL", "4XL").Replace("XXXL", "3XL").Replace("XXL", "2XL");

            int indice = Array.IndexOf(OrdenLetras, normal);
            if (indice >= 0)
                {
                grupo = 1;
                return indice;
                }

            grupo = 2;
            return original.IndexOf(talla);
            }

        private static string Medida(double valor)
            {
            return valor.ToString("0.0", CultureInfo.CurrentCulture);
            }

        private static string Recortar(string texto, double anchoMaximo, double tamano)
            {
            texto = texto ?? string.Empty;

            if (AnchoTexto(texto, tamano, false) <= anchoMaximo)
                return texto;

            while (texto.Length > 1 && AnchoTexto(texto + "...", tamano, false) > anchoMaximo)
                texto = texto.Substring(0, texto.Length - 1);

            return texto.TrimEnd() + "...";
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
