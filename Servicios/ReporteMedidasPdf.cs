using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TithorAutomation.Modelos;

namespace TithorAutomation.Servicios
    {
    // Genera un PDF sencillo con el ancho y alto de cada pieza, agrupado por molde.
    // Escribe el PDF a mano (texto Helvetica) para no depender de librerías externas.
    public class ReporteMedidasPdf
        {
        private const double AnchoPagina = 595;   // A4 en puntos
        private const double AltoPagina = 842;
        private const double Margen = 50;

        private static readonly Encoding Ansi = Encoding.GetEncoding(1252);

        private readonly List<StringBuilder> paginas = new List<StringBuilder>();
        private StringBuilder paginaActual;
        private double y;

        public static void Generar(string rutaPdf, string nombreProducto, IList<Molde> moldes)
            {
            new ReporteMedidasPdf().Construir(rutaPdf, nombreProducto, moldes);
            }

        private void Construir(string rutaPdf, string nombreProducto, IList<Molde> moldes)
            {
            NuevaPagina();

            Escribir(nombreProducto, Margen, 18, true);
            y -= 8;

            string capaAnterior = null;
            string grupoAnterior = null;

            foreach (Molde molde in OrdenarPorCapa(moldes))
                {
                if (molde == null || molde.AnchoCm <= 0 || molde.AltoCm <= 0)
                    continue;

                string capa = string.IsNullOrWhiteSpace(molde.Capa) ? "(sin capa)" : molde.Capa;
                string grupo = string.IsNullOrWhiteSpace(molde.Grupo) ? "(sin grupo)" : molde.Grupo;

                // Cada capa (camiseta varón, dama, raglan...) es un bloque propio.
                if (!string.Equals(capa, capaAnterior, StringComparison.OrdinalIgnoreCase))
                    {
                    y -= 14;
                    Escribir(capa, Margen, 15, true);
                    capaAnterior = capa;
                    grupoAnterior = null;
                    }

                if (!string.Equals(grupo, grupoAnterior, StringComparison.OrdinalIgnoreCase))
                    {
                    y -= 6;
                    Escribir(grupo, Margen + 15, 12, true);
                    grupoAnterior = grupo;
                    }

                string pieza = string.IsNullOrWhiteSpace(molde.Pieza) ? molde.NombreObjeto : molde.Pieza;

                Escribir(
                    pieza + "   " + Cm(molde.AnchoCm) + " x " + Cm(molde.AltoCm),
                    Margen + 30,
                    11,
                    false
                );
                }

            GuardarPdf(rutaPdf);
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
                if (molde == null)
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

        private void NuevaPagina()
            {
            paginaActual = new StringBuilder();
            paginas.Add(paginaActual);
            y = AltoPagina - Margen;
            }

        private void Escribir(string texto, double x, double tamano, bool negrita)
            {
            if (y - tamano < Margen)
                NuevaPagina();

            y -= tamano + 4;

            paginaActual.Append("BT /")
                .Append(negrita ? "F2 " : "F1 ")
                .Append(Num(tamano)).Append(" Tf ")
                .Append(Num(x)).Append(' ').Append(Num(y)).Append(" Td (")
                .Append(Escapar(texto ?? string.Empty))
                .Append(") Tj ET\n");
            }

        private static string Num(double valor)
            {
            return valor.ToString("0.##", CultureInfo.InvariantCulture);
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
