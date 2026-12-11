using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using VGCore;
using TithorAutomation.Modelos;

namespace TithorAutomation.Servicios
{
    public sealed class PiezaEscalable
    {
        public string Pieza { get; set; }
        public string Talla { get; set; }
        public Shape Contenedor { get; set; }
        public string Estado { get; set; }
        public string Clave { get; set; }
        public bool TieneContenido { get; set; }
        public string Diseno { get; set; }
        public string Corte { get; set; }
        public string NombreGrupo { get; set; }
        public int FilaExcel { get; set; }
        public string NombreVariable { get; set; }
        public string NumeroVariable { get; set; }
        public bool AlinearBase { get; set; }
        // Mangas de camisetas: el diseño se apoya 2 cm sobre la base y una franja de color rellena ese espacio.
        public bool ElevarBase { get; set; }
        // Datos del contenedor leídos una sola vez al analizar, para no volver a
        // preguntarlos a CorelDRAW al validar ni al comparar la firma.
        public int IdContenedor { get; set; }
        public string HuellaContenedor { get; set; }
    }

    public sealed class EscaladorPowerClip
    {
        // Lo leído de cada diseño base (por StaticID) se reutiliza en todo el lote:
        // varias tareas (cortes, tallas) usan la misma pieza de referencia.
        private readonly Dictionary<int, PlanTextos> cacheTextos = new Dictionary<int, PlanTextos>();
        private readonly Dictionary<int, PlanFranja> cacheFranja = new Dictionary<int, PlanFranja>();

        // Llamar al iniciar cada aplicación: el usuario pudo editar el diseño entre corridas.
        public void LimpiarCacheDisenos()
        {
            cacheTextos.Clear();
            cacheFranja.Clear();
        }

        private PlanTextos ObtenerPlanTextos(Shape diseno)
        {
            int id = diseno.StaticID;
            PlanTextos plan;
            if (!cacheTextos.TryGetValue(id, out plan)) cacheTextos[id] = plan = CrearPlanTextos(diseno);
            return plan;
        }

        private PlanFranja ObtenerPlanFranja(Shape diseno)
        {
            int id = diseno.StaticID;
            PlanFranja plan;
            if (!cacheFranja.TryGetValue(id, out plan)) cacheFranja[id] = plan = CrearPlanFranja(diseno);
            return plan;
        }

        public static bool InterpretarNombre(string nombre, out string pieza, out string talla)
        {
            pieza = talla = null;
            string codigo = AnalizadorMasterCorel.NormalizarCodigo(nombre ?? "");
            Match match = Regex.Match(codigo, @"^funda_(s|m|l)_(frente|espalda|lateral_derecho|lateral_izquierdo)$");
            if (!match.Success) return false;
            talla = match.Groups[1].Value.ToUpperInvariant();
            switch (match.Groups[2].Value)
            {
                case "frente": pieza = "Frente"; break;
                case "espalda": pieza = "Espalda"; break;
                case "lateral_derecho": pieza = "Lateral derecho"; break;
                default: pieza = "Lateral izquierdo"; break;
            }
            return true;
        }

        public static void CalcularTamanoCobertura(double anchoDiseno, double altoDiseno, double anchoDestino, double altoDestino, out double anchoFinal, out double altoFinal)
            {
            if (!Positivo(anchoDiseno) || !Positivo(altoDiseno) || !Positivo(anchoDestino) || !Positivo(altoDestino))
                throw new InvalidOperationException("El diseño y el molde deben tener dimensiones mayores que cero.");

            double escalaPorAlto = altoDestino / altoDiseno;

            anchoFinal = anchoDiseno * escalaPorAlto;
            altoFinal = altoDestino;

            if (anchoFinal < anchoDestino)
                {
                double escalaPorAncho = anchoDestino / anchoDiseno;

                anchoFinal = anchoDestino;
                altoFinal = altoDiseno * escalaPorAncho;
                }

            if (!Positivo(anchoFinal) || !Positivo(altoFinal))
                throw new InvalidOperationException("Las dimensiones resultantes no son válidas.");
            }

        private static bool Positivo(double valor) => valor > 0 && !double.IsNaN(valor) && !double.IsInfinity(valor);

        public static string TallaDelGrupo(string nombre)
        {
            string codigo = AnalizadorMasterCorel.NormalizarCodigo(nombre ?? "");
            // Compatibilidad con documentos copiados antes de conservar los nombres originales.
            Match match = Regex.Match(codigo, @"^(?:prod_.+_)?molde_(s|m|l)$");
            return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
        }

        public static bool InterpretarPiezaEnGrupo(string nombre, string tallaGrupo, out string pieza, out string talla)
        {
            if (InterpretarNombre(nombre, out pieza, out talla))
                return tallaGrupo == null || talla == tallaGrupo;
            if (tallaGrupo == null) return false;
            string codigo = AnalizadorMasterCorel.NormalizarCodigo(nombre ?? "");
            if (codigo == "lado_derecho") codigo = "lateral_derecho";
            if (codigo == "lado_izquierdo") codigo = "lateral_izquierdo";
            return InterpretarNombre("funda_" + tallaGrupo.ToLowerInvariant() + "_" + codigo, out pieza, out talla);
        }

        public static bool MismoDocumento(Document a, Document b)
        {
            return MismoObjetoCom(a, b);
        }

        public static bool MismoObjetoCom(object a, object b)
        {
            if (a == null || b == null) return false;
            IntPtr pa = IntPtr.Zero, pb = IntPtr.Zero;
            try
            {
                pa = Marshal.GetIUnknownForObject(a);
                pb = Marshal.GetIUnknownForObject(b);
                return pa == pb;
            }
            finally
            {
                if (pa != IntPtr.Zero) Marshal.Release(pa);
                if (pb != IntPtr.Zero) Marshal.Release(pb);
            }
        }

        public List<PiezaEscalable> Analizar(Document documento)
        {
            var resultado = new List<PiezaEscalable>();
            for (int p = 1; p <= documento.Pages.Count; p++)
            {
                Page pagina = documento.Pages[p];
                for (int l = 1; l <= pagina.Layers.Count; l++)
                {
                    Layer capa = pagina.Layers[l];
                    // El copiador crea esta capa. Se excluyen masters y diseños de otras capas.
                    if (!string.Equals(capa.Name, NombresCorel.CapaProduccion, StringComparison.OrdinalIgnoreCase)) continue;
                    Recorrer(capa.Shapes, resultado, p, !capa.Editable || !capa.Visible);
                }
            }
            return resultado;
        }

        private void Recorrer(Shapes objetos, List<PiezaEscalable> resultado, int pagina, bool bloqueado, string tallaGrupo = null)
        {
            for (int i = 1; i <= objetos.Count; i++)
            {
                Shape objeto = objetos[i];
                bool noEditable = bloqueado || objeto.Locked;
                string pieza, talla;
                string tallaPropia = objeto.Type == cdrShapeType.cdrGroupShape ? TallaDelGrupo(objeto.Name) : null;
                if (tallaPropia != null)
                {
                    Recorrer(objeto.Shapes, resultado, pagina, noEditable, tallaPropia);
                    continue;
                }
                if (InterpretarPiezaEnGrupo(objeto.Name, tallaGrupo, out pieza, out talla))
                {
                    var entrada = new PiezaEscalable { Pieza = pieza, Talla = talla };
                    Shape contenedor = ResolverContenedor(objeto);
                    entrada.Clave = pagina + ":" + objeto.StaticID;
                    LeerContenedor(entrada, objeto, contenedor, noEditable);
                    resultado.Add(entrada);
                    continue;
                }
                // No se recorren los diseños dentro de los PowerClips.
                if (objeto.Type == cdrShapeType.cdrGroupShape && objeto.PowerClip == null)
                    Recorrer(objeto.Shapes, resultado, pagina, noEditable, tallaGrupo);
            }
        }

        public List<PiezaEscalable> AnalizarPedido(Document documento, PlanProduccion plan)
        {
            if (documento == null) throw new ArgumentNullException(nameof(documento));
            if (plan == null || plan.Moldes == null || plan.Moldes.Count == 0)
                throw new InvalidOperationException("No existe un pedido copiado para iniciar el escalado guiado.");

            Dictionary<string, Shape> grupos = ObtenerGruposProduccion(documento);
            List<PiezaEscalable> resultado = new List<PiezaEscalable>();

            foreach (MoldeProduccion solicitud in plan.Moldes)
            {
                List<string> nombresPiezas = ObtenerPiezasSolicitud(solicitud);
                Shape grupo = null;

                if (!string.IsNullOrWhiteSpace(solicitud.NombreDestino))
                    grupos.TryGetValue(solicitud.NombreDestino, out grupo);

                // Leer los nombres del grupo una vez y buscar cada pieza en el índice.
                Dictionary<string, Shape> indice = grupo == null ? null : CrearIndiceNombres(grupo);

                foreach (string nombrePieza in nombresPiezas)
                    resultado.Add(CrearPiezaPedido(grupo, indice, solicitud, nombrePieza));
            }

            return resultado;
        }

        internal static Dictionary<string, Shape> ObtenerGruposProduccion(Document documento)
        {
            Dictionary<string, Shape> grupos = new Dictionary<string, Shape>(StringComparer.OrdinalIgnoreCase);

            for (int p = 1; p <= documento.Pages.Count; p++)
            {
                Page pagina = documento.Pages[p];

                for (int l = 1; l <= pagina.Layers.Count; l++)
                {
                    Layer capa = pagina.Layers[l];

                    if (!string.Equals(capa.Name, NombresCorel.CapaProduccion, StringComparison.OrdinalIgnoreCase))
                        continue;

                    for (int i = 1; i <= capa.Shapes.Count; i++)
                    {
                        Shape objeto = capa.Shapes[i];
                        string nombre = (objeto.Name ?? string.Empty).Trim();

                        if (string.IsNullOrWhiteSpace(nombre)) continue;
                        if (grupos.ContainsKey(nombre))
                            throw new InvalidOperationException("El nombre de producción '" + nombre + "' está duplicado. Separe los pedidos en documentos distintos o elimine las copias sobrantes antes de escalar.");
                        grupos.Add(nombre, objeto);
                    }
                }
            }

            return grupos;
        }

        private List<string> ObtenerPiezasSolicitud(MoldeProduccion solicitud)
        {
            List<string> piezas = new List<string>();

            if (solicitud.PiezasIncluidas != null && solicitud.PiezasIncluidas.Count > 0)
            {
                piezas.AddRange(solicitud.PiezasIncluidas);
                return piezas;
            }

            if ((solicitud.CodigoProducto ?? string.Empty).IndexOf("FUNDA", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string talla = (solicitud.Talla ?? string.Empty).Trim().ToLowerInvariant();
                piezas.Add("funda_" + talla + "_frente");
                piezas.Add("funda_" + talla + "_espalda");
                piezas.Add("funda_" + talla + "_lateral_izquierdo");
                piezas.Add("funda_" + talla + "_lateral_derecho");
            }

            return piezas;
        }

        public static string ObtenerCorteEscalar(MoldeProduccion solicitud)
        {
            bool esShort = string.Equals(solicitud.Pieza, "Short", StringComparison.OrdinalIgnoreCase);
            string valor = esShort ? solicitud.ObtenerCampo("tipo_short") : solicitud.ObtenerCampo("corte");
            if (string.IsNullOrWhiteSpace(valor)) valor = solicitud.ObtenerCampo("corte");
            string corte = AnalizadorMasterCorel.NormalizarCodigo(valor ?? string.Empty);
            switch (corte)
            {
                case "varon":
                case "hombre":
                case "masculino": return "Varón";
                case "dama":
                case "mujer":
                case "femenino": return "Mujer";
                case "falda":
                case "short_falda":
                case "falda_short": return "Falda short";
                case "basket": return "Basket";
                case "porrista": return "Porrista";
                case "": return "General";
                default: return corte.Replace('_', ' ');
            }
        }

        private PiezaEscalable CrearPiezaPedido(Shape grupo, Dictionary<string, Shape> indice, MoldeProduccion solicitud, string nombrePieza)
        {
            PiezaEscalable entrada = new PiezaEscalable
            {
                Diseno = solicitud.Diseno ?? string.Empty,
                Corte = ObtenerCorteEscalar(solicitud),
                NombreGrupo = solicitud.NombreDestino ?? string.Empty,
                FilaExcel = solicitud.FilaExcel,
                Talla = (solicitud.Talla ?? string.Empty).ToUpperInvariant(),
                Pieza = NombrePiezaVisible(nombrePieza),
                NombreVariable = solicitud.ObtenerCampo("nombre"),
                NumeroVariable = solicitud.ObtenerCampo("numero"),
                // Aplicar a todas las piezas de cualquier tipo de short,
                // incluidas falda y pretina, sin depender del nombre de la pieza.
                AlinearBase = string.Equals(solicitud.Pieza, "Short", StringComparison.OrdinalIgnoreCase),
                // Solo las mangas de camisetas; el resto de piezas y las fundas no cambian.
                ElevarBase = (solicitud.CodigoProducto ?? string.Empty).IndexOf("CAMISETA", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    AnalizadorMasterCorel.NormalizarCodigo(nombrePieza).Contains("manga")
            };

            if (grupo == null)
            {
                entrada.Clave = entrada.NombreGrupo + ":" + AnalizadorMasterCorel.NormalizarCodigo(nombrePieza);
                entrada.Estado = "Grupo no encontrado";
                return entrada;
            }

            Shape objeto;
            indice.TryGetValue(AnalizadorMasterCorel.NormalizarCodigo(nombrePieza), out objeto);

            if (objeto == null)
            {
                entrada.Clave = grupo.StaticID + ":" + AnalizadorMasterCorel.NormalizarCodigo(nombrePieza);
                entrada.Estado = "Pieza no encontrada";
                return entrada;
            }

            Shape contenedor = ResolverContenedor(objeto);
            entrada.Clave = grupo.StaticID + ":" + objeto.StaticID;
            LeerContenedor(entrada, objeto, contenedor, grupo.Locked || objeto.Locked);
            return entrada;
        }

        // Lee el contenedor una sola vez: estado, dimensiones, posición y si ya tiene diseño.
        private void LeerContenedor(PiezaEscalable entrada, Shape objeto, Shape contenedor, bool bloqueado)
        {
            entrada.Contenedor = contenedor;
            if (contenedor == null)
            {
                entrada.Estado = "Sin contenedor único";
                entrada.HuellaContenedor = "";
                return;
            }

            int id = contenedor.StaticID;
            double ancho = contenedor.SizeWidth;
            double alto = contenedor.SizeHeight;
            entrada.IdContenedor = id;
            entrada.HuellaContenedor = id + ":" +
                ancho.ToString("R", CultureInfo.InvariantCulture) + ":" +
                alto.ToString("R", CultureInfo.InvariantCulture) + ":" +
                contenedor.CenterX.ToString("R", CultureInfo.InvariantCulture) + ":" +
                contenedor.CenterY.ToString("R", CultureInfo.InvariantCulture);
            entrada.Estado = bloqueado || RutaBloqueada(objeto, contenedor, false) ? "Bloqueado u oculto" :
                !Positivo(alto) || !Positivo(ancho) ? "Dimensiones inválidas" : "Listo";
            entrada.TieneContenido = TieneDisenoAplicado(contenedor);
        }

        // Mismo recorrido que BuscarObjetoPorNombre: gana el primer objeto con cada nombre.
        private Dictionary<string, Shape> CrearIndiceNombres(Shape raiz)
        {
            var indice = new Dictionary<string, Shape>(StringComparer.Ordinal);
            AgregarAlIndice(raiz, indice);
            return indice;
        }

        private void AgregarAlIndice(Shape objeto, Dictionary<string, Shape> indice)
        {
            string nombre = AnalizadorMasterCorel.NormalizarCodigo(ObtenerNombreSeguro(objeto));
            if (!indice.ContainsKey(nombre)) indice.Add(nombre, objeto);

            if (objeto.Type != cdrShapeType.cdrGroupShape || objeto.PowerClip != null)
                return;

            for (int i = 1; i <= objeto.Shapes.Count; i++)
                AgregarAlIndice(objeto.Shapes[i], indice);
        }

        private Shape BuscarObjetoPorNombre(Shape raiz, string nombreBuscado)
        {
            string buscado = AnalizadorMasterCorel.NormalizarCodigo(nombreBuscado);
            if (AnalizadorMasterCorel.NormalizarCodigo(ObtenerNombreSeguro(raiz)) == buscado)
                return raiz;

            if (raiz.Type != cdrShapeType.cdrGroupShape || raiz.PowerClip != null)
                return null;

            for (int i = 1; i <= raiz.Shapes.Count; i++)
            {
                Shape encontrado = BuscarObjetoPorNombre(raiz.Shapes[i], nombreBuscado);
                if (encontrado != null) return encontrado;
            }

            return null;
        }

        private string NombrePiezaVisible(string nombre)
        {
            string codigo = AnalizadorMasterCorel.NormalizarCodigo(nombre);

            if (codigo.StartsWith("funda_") && codigo.EndsWith("_frente")) return "Frente";
            if (codigo.StartsWith("funda_") && codigo.EndsWith("_espalda")) return "Espalda";
            if (codigo.EndsWith("lateral_izquierdo")) return "Lateral izquierdo";
            if (codigo.EndsWith("lateral_derecho")) return "Lateral derecho";
            if (codigo.StartsWith("frente")) return "Frente";
            if (codigo == "espalda") return "Espalda";
            if (codigo.Contains("manga_larga") && codigo.EndsWith("izquierda")) return "Manga larga izquierda";
            if (codigo.Contains("manga_larga") && codigo.EndsWith("derecha")) return "Manga larga derecha";
            if ((codigo.Contains("manga_corta") || codigo == "manga_izquierda") && codigo.EndsWith("izquierda")) return "Manga corta izquierda";
            if ((codigo.Contains("manga_corta") || codigo == "manga_derecha") && codigo.EndsWith("derecha")) return "Manga corta derecha";
            if ((codigo.Contains("short") || codigo.Contains("pierna")) && (codigo.EndsWith("izquierdo") || codigo.EndsWith("izquierda"))) return "Short izquierdo";
            if ((codigo.Contains("short") || codigo.Contains("pierna")) && (codigo.EndsWith("derecho") || codigo.EndsWith("derecha"))) return "Short derecho";

            return nombre.Replace('_', ' ');
        }

        private string ObtenerNombreSeguro(Shape objeto)
        {
            try { return (objeto.Name ?? string.Empty).Trim(); }
            catch { return string.Empty; }
        }

        private Shape ResolverContenedor(Shape objeto)
        {
            if (objeto.PowerClip != null) return objeto;
            if (objeto.Type == cdrShapeType.cdrGroupShape)
            {
                var contenedores = new List<Shape>();
                BuscarPowerClips(objeto.Shapes, contenedores);
                return contenedores.Count == 1 ? contenedores[0] : null;
            }
            if (objeto.Type == cdrShapeType.cdrRectangleShape || objeto.Type == cdrShapeType.cdrEllipseShape)
                return objeto;
            if (objeto.Type == cdrShapeType.cdrCurveShape && objeto.Curve.Closed) return objeto;
            return null;
        }

        private bool RutaBloqueada(Shape raiz, Shape destino, bool bloqueado)
        {
            bloqueado = bloqueado || raiz.Locked;
            if (raiz.StaticID == destino.StaticID) return bloqueado;
            if (raiz.Type == cdrShapeType.cdrGroupShape)
                for (int i = 1; i <= raiz.Shapes.Count; i++)
                    if (RutaBloqueada(raiz.Shapes[i], destino, bloqueado)) return true;
            return false;
        }

        private void BuscarPowerClips(Shapes objetos, List<Shape> encontrados)
        {
            for (int i = 1; i <= objetos.Count; i++)
            {
                Shape objeto = objetos[i];
                if (objeto.PowerClip != null) encontrados.Add(objeto);
                else if (objeto.Type == cdrShapeType.cdrGroupShape) BuscarPowerClips(objeto.Shapes, encontrados);
            }
        }

        // Sube por grupos y PowerClips desde "objeto" (pocos saltos) en lugar de
        // recorrer todo el contenido del diseño o del molde, que con diseños grandes
        // hacía miles de llamadas a Corel y dejaba la validación parada.
        private static bool EsDescendienteDe(Shape objeto, int idAncestro)
        {
            Shape actual = objeto;
            for (int nivel = 0; actual != null && nivel < 64; nivel++)
            {
                if (actual.StaticID == idAncestro) return true;
                Shape padre = null;
                try { padre = actual.ParentGroup; } catch (COMException) { }
                if (padre == null)
                    try { padre = actual.PowerClipParent; } catch (COMException) { }
                actual = padre;
            }
            return false;
        }

        // Solo los objetos insertados por Tithor se consideran diseños reemplazables.
        // Los textos y otros elementos originales del molde se conservan.
        private bool EsDisenoAplicado(Shape objeto)
        {
            return objeto != null && (objeto.Name ?? string.Empty).StartsWith("TITHOR_DISENO_", StringComparison.OrdinalIgnoreCase);
        }

        private bool TieneDisenoAplicado(Shape contenedor)
        {
            if (contenedor == null || contenedor.PowerClip == null) return false;

            Shapes contenido = contenedor.PowerClip.Shapes;
            for (int i = 1; i <= contenido.Count; i++)
                if (EsDisenoAplicado(contenido[i])) return true;

            return false;
        }

        // comprobarSeparacion = false cuando el diseño sale de su propia capa y los
        // destinos de TITHOR_PRODUCCION: no pueden estar uno dentro del otro.
        public void Validar(Shape diseno, IList<PiezaEscalable> destinos, bool reemplazar, bool comprobarSeparacion = true)
        {
            if (diseno == null)
                throw new InvalidOperationException("Seleccione un único grupo o un PowerClip plantilla con contenido.");
            if (destinos.Count == 0) throw new InvalidOperationException("No hay piezas para esa selección.");

            // Lo barato primero: estados y contenido ya leídos al analizar, sin llamar a Corel.
            foreach (PiezaEscalable destino in destinos)
            {
                if (destino.Estado != "Listo")
                    throw new InvalidOperationException(destino.Pieza + " " + destino.Talla + ": " + destino.Estado + ".");
                if (destino.TieneContenido && !reemplazar)
                    throw new InvalidOperationException("Hay PowerClips con diseños aplicados. Active Reemplazar contenido existente si desea sustituir esos diseños.");
            }
            if (destinos.Select(x => x.IdContenedor).Distinct().Count() != destinos.Count)
                throw new InvalidOperationException("Se detectaron contenedores duplicados. Revise los grupos del documento.");

            // Diseño: unas pocas lecturas, una sola vez.
            bool esGrupo = diseno.Type == cdrShapeType.cdrGroupShape;
            PowerClip clip = esGrupo ? null : diseno.PowerClip;
            if (!esGrupo && (clip == null || clip.Shapes.Count == 0))
                throw new InvalidOperationException("Seleccione un único grupo o un PowerClip plantilla con contenido.");
            if (!Positivo(diseno.SizeWidth) || !Positivo(diseno.SizeHeight))
                throw new InvalidOperationException("El diseño y el molde deben tener dimensiones mayores que cero.");

            if (!comprobarSeparacion) return;
            int idDiseno = diseno.StaticID;
            foreach (PiezaEscalable destino in destinos)
            {
                Shape contenedor = destino.Contenedor;
                if (EsDescendienteDe(contenedor, idDiseno) || EsDescendienteDe(diseno, destino.IdContenedor))
                    throw new InvalidOperationException("El diseño debe estar separado de los moldes de destino.");
            }
        }

        private static T? LeerFormatoTexto<T>(Func<T> leer, string propiedad) where T : struct
        {
            try { return leer(); }
            catch (COMException ex)
            {
                RegistroDiagnostico.Guardar(ex, "Advertencia: no se pudo leer " + propiedad);
                return null;
            }
        }

        private static void RestaurarFormatoTexto(Action restaurar, string propiedad)
        {
            try { restaurar(); }
            catch (COMException ex)
            {
                RegistroDiagnostico.Guardar(ex, "Advertencia: Corel rechazó restaurar " + propiedad +
                    ". El texto se reemplazó; revisar visualmente su formato.");
            }
        }

        private static bool EspaciadoValido(float? valor)
        {
            return valor.HasValue && valor.Value >= 0 &&
                !float.IsNaN(valor.Value) && !float.IsInfinity(valor.Value);
        }

        private static void ReemplazarTextoConEspaciado(VGCore.Text texto, string nuevoTexto)
        {
            if (texto == null) return;
            TextRange story = texto.Story;
            bool esArtistico = texto.IsArtisticText;
            var tipoLinea = LeerFormatoTexto(() => story.LineSpacingType, "LineSpacingType");
            var linea = LeerFormatoTexto(() => story.LineSpacing, "LineSpacing");
            var antes = esArtistico ? (float?)null : LeerFormatoTexto(() => story.ParaSpacingBefore, "ParaSpacingBefore");
            var despues = esArtistico ? (float?)null : LeerFormatoTexto(() => story.ParaSpacingAfter, "ParaSpacingAfter");
            var caracteres = LeerFormatoTexto(() => story.CharSpacing, "CharSpacing");
            var palabras = LeerFormatoTexto(() => story.WordSpacing, "WordSpacing");
            var kerning = LeerFormatoTexto(() => story.RangeKerning, "RangeKerning");

            // Reemplazar el texto es obligatorio: sus errores siguen deteniendo la
            // operación. Solo las propiedades auxiliares de formato son tolerantes.
            story.Text = nuevoTexto ?? string.Empty;
            story = texto.Story;
            if (string.IsNullOrEmpty(nuevoTexto)) return;

            if (EspaciadoValido(caracteres))
                RestaurarFormatoTexto(() =>
                {
                    if (Math.Abs(story.CharSpacing - caracteres.Value) > 0.001f)
                        story.CharSpacing = caracteres.Value;
                }, "CharSpacing");
            // Sin espacios entre palabras, WordSpacing no tiene nada que ajustar.
            if (EspaciadoValido(palabras) && nuevoTexto.Any(char.IsWhiteSpace))
                RestaurarFormatoTexto(() =>
                {
                    if (Math.Abs(story.WordSpacing - palabras.Value) > 0.001f)
                        story.WordSpacing = palabras.Value;
                }, "WordSpacing");
            if (tipoLinea.HasValue && EspaciadoValido(linea))
                RestaurarFormatoTexto(() =>
                {
                    if (esArtistico)
                    {
                        if (story.LineSpacingType != tipoLinea.Value || Math.Abs(story.LineSpacing - linea.Value) > 0.001f)
                            story.SetLineSpacing(tipoLinea.Value, linea.Value);
                    }
                    else if (EspaciadoValido(antes) && EspaciadoValido(despues))
                    {
                        if (story.LineSpacingType != tipoLinea.Value || Math.Abs(story.LineSpacing - linea.Value) > 0.001f ||
                            Math.Abs(story.ParaSpacingBefore - antes.Value) > 0.001f ||
                            Math.Abs(story.ParaSpacingAfter - despues.Value) > 0.001f)
                            story.SetLineSpacing(tipoLinea.Value, linea.Value, antes.Value, despues.Value);
                    }
                }, "Interlineado y párrafos");
            if (kerning.HasValue)
                RestaurarFormatoTexto(() =>
                {
                    if (story.RangeKerning != kerning.Value) story.RangeKerning = kerning.Value;
                }, "RangeKerning");
        }

        private void ReemplazarVariables(Shape objeto, PiezaEscalable destino)
        {
            ReemplazarVariables(objeto, destino, new HashSet<string>(StringComparer.Ordinal));
        }

        private void ReemplazarVariables(Shape objeto, PiezaEscalable destino, HashSet<string> visitados)
        {
            if (objeto == null || !visitados.Add(objeto.StaticID.ToString())) return;

            if (objeto.Type == cdrShapeType.cdrTextShape)
                ProcesarTexto(objeto, destino);

            RecorrerHijosTexto(objeto, (hijo, paso) => ReemplazarVariables(hijo, destino, visitados));
        }

        // Paso para llegar a un texto desde la raíz del diseño:
        // 0 = Shapes[I] de un grupo, 1 = PowerClip.Shapes[I], 2 = Effects[I].ControlPath.Effects[J].TextOnPath.Text.
        private struct PasoRuta
        {
            public int Tipo, I, J;
        }

        private sealed class RutaTexto
        {
            public PasoRuta[] Pasos;
            public string Nombre;
        }

        // Plan de textos del diseño, calculado una sola vez por diseño.
        private sealed class PlanTextos
        {
            public List<RutaTexto> Rutas = new List<RutaTexto>();
            public bool RaizPowerClip;
            public int ContenidoRaiz;
        }

        // Recorre los hijos que pueden contener textos (mismo orden que antes):
        // efectos de trayecto, hijos de grupo y contenido de PowerClip.
        private void RecorrerHijosTexto(Shape objeto, Action<Shape, PasoRuta> visitar)
        {
            // Los textos asociados a una línea no son hijos de un grupo normal.
            // Recorrer sus efectos permite encontrarlos incluso si Shapes no los enumera.
            // Solo curvas y formas simples pueden ser trayecto de un texto: en Corel 27
            // leer Effects de otros tipos (mapas de bits, símbolos, etc.) rompe Corel
            // con RPC_E_SERVERFAULT y deja la operación detenida.
            if (PuedeSerTrayecto(objeto))
            {
                Effects efectos = null;
                int cantidad = 0;
                try { efectos = objeto.Effects; cantidad = efectos.Count; }
                catch (COMException ex)
                {
                    RegistroDiagnostico.Guardar(ex, "Advertencia: no se pudieron leer los efectos de " +
                        objeto.Type + " '" + ObtenerNombreSeguro(objeto) + "'. Se omiten.");
                    cantidad = 0;
                }
                for (int i = 1; i <= cantidad; i++)
                {
                    Effect efecto = efectos[i];
                    if (efecto.Type != cdrEffectType.cdrControlPath) continue;
                    Effects asociados = efecto.ControlPath.Effects;
                    for (int j = 1; j <= asociados.Count; j++)
                    {
                        Effect asociado = asociados[j];
                        if (asociado.Type == cdrEffectType.cdrTextOnPath)
                            visitar(asociado.TextOnPath.Text, new PasoRuta { Tipo = 2, I = i, J = j });
                    }
                }
            }

            if (objeto.Type == cdrShapeType.cdrGroupShape && objeto.PowerClip == null)
            {
                Shapes hijos = objeto.Shapes;
                int cantidad = hijos.Count;
                for (int i = 1; i <= cantidad; i++)
                    visitar(hijos[i], new PasoRuta { Tipo = 0, I = i });
            }

            if (objeto.PowerClip != null)
            {
                Shapes contenido = objeto.PowerClip.Shapes;
                int cantidad = contenido.Count;
                for (int i = 1; i <= cantidad; i++)
                    visitar(contenido[i], new PasoRuta { Tipo = 1, I = i });
            }
        }

        // Recorre el diseño original una vez y guarda dónde están sus textos.
        private PlanTextos CrearPlanTextos(Shape diseno)
        {
            var plan = new PlanTextos();
            plan.RaizPowerClip = diseno.PowerClip != null;
            if (plan.RaizPowerClip) plan.ContenidoRaiz = diseno.PowerClip.Shapes.Count;
            var visitados = new HashSet<int>();
            var ruta = new List<PasoRuta>();
            Action<Shape> recorrer = null;
            recorrer = objeto =>
            {
                if (objeto == null || !visitados.Add(objeto.StaticID)) return;
                if (objeto.Type == cdrShapeType.cdrTextShape)
                    plan.Rutas.Add(new RutaTexto { Pasos = ruta.ToArray(), Nombre = ObtenerNombreSeguro(objeto) });
                RecorrerHijosTexto(objeto, (hijo, paso) =>
                {
                    ruta.Add(paso);
                    recorrer(hijo);
                    ruta.RemoveAt(ruta.Count - 1);
                });
            };
            recorrer(diseno);
            return plan;
        }

        // Sigue una ruta del diseño original dentro de la copia. Devuelve null si no coincide.
        private static Shape SeguirRuta(Shape copia, PlanTextos plan, RutaTexto ruta)
        {
            try
            {
                Shape actual = copia;
                int inicio = 0;
                if (plan.RaizPowerClip)
                {
                    // La copia es el contenido extraído: uno solo, o agrupado en el mismo orden.
                    if (ruta.Pasos.Length == 0 || ruta.Pasos[0].Tipo != 1) return null;
                    int i = ruta.Pasos[0].I;
                    if (plan.ContenidoRaiz == 1) { if (i != 1) return null; }
                    else
                    {
                        if (copia.Type != cdrShapeType.cdrGroupShape) return null;
                        Shapes hijos = copia.Shapes;
                        if (hijos.Count != plan.ContenidoRaiz) return null;
                        actual = hijos[i];
                    }
                    inicio = 1;
                }
                for (int k = inicio; k < ruta.Pasos.Length && actual != null; k++)
                {
                    PasoRuta paso = ruta.Pasos[k];
                    if (paso.Tipo == 0)
                    {
                        Shapes hijos = actual.Shapes;
                        if (paso.I > hijos.Count) return null;
                        actual = hijos[paso.I];
                    }
                    else if (paso.Tipo == 1)
                    {
                        if (actual.PowerClip == null) return null;
                        Shapes contenido = actual.PowerClip.Shapes;
                        if (paso.I > contenido.Count) return null;
                        actual = contenido[paso.I];
                    }
                    else
                    {
                        Effects efectos = actual.Effects;
                        if (paso.I > efectos.Count) return null;
                        Effect efecto = efectos[paso.I];
                        if (efecto.Type != cdrEffectType.cdrControlPath) return null;
                        Effects asociados = efecto.ControlPath.Effects;
                        if (paso.J > asociados.Count) return null;
                        Effect asociado = asociados[paso.J];
                        if (asociado.Type != cdrEffectType.cdrTextOnPath) return null;
                        actual = asociado.TextOnPath.Text;
                    }
                }
                if (actual == null || actual.Type != cdrShapeType.cdrTextShape) return null;
                if (!string.Equals(ObtenerNombreSeguroEstatico(actual), ruta.Nombre, StringComparison.Ordinal)) return null;
                return actual;
            }
            catch (COMException) { return null; }
        }

        private static string ObtenerNombreSeguroEstatico(Shape objeto)
        {
            try { return (objeto.Name ?? string.Empty).Trim(); }
            catch { return string.Empty; }
        }

        // Va directo a los textos de la copia usando el plan. Si la copia no coincide
        // con el original, recorre todo como antes.
        private void ReemplazarVariables(Shape copia, PiezaEscalable destino, PlanTextos plan)
        {
            if (plan == null) { ReemplazarVariables(copia, destino); return; }
            if (plan.Rutas.Count == 0) return;

            var textos = new List<Shape>(plan.Rutas.Count);
            foreach (RutaTexto ruta in plan.Rutas)
            {
                Shape texto = SeguirRuta(copia, plan, ruta);
                if (texto == null) { ReemplazarVariables(copia, destino); return; }
                textos.Add(texto);
            }
            foreach (Shape texto in textos)
                ProcesarTexto(texto, destino);
        }

        private void ProcesarTexto(Shape objeto, PiezaEscalable destino)
        {
            string nombreObjeto = AnalizadorMasterCorel.NormalizarCodigo(ObtenerNombreSeguro(objeto));
            // (cuerpo anterior del bloque de texto de ReemplazarVariables)
            {
                bool enTrayecto = false;
                // La variable puede estar en la línea de control, no en el texto.
                Effects efectosTexto = null;
                int cantidadTexto = 0;
                try { efectosTexto = objeto.Effects; cantidadTexto = efectosTexto.Count; }
                catch (COMException ex)
                {
                    RegistroDiagnostico.Guardar(ex, "Advertencia: no se pudieron leer los efectos del texto '" + ObtenerNombreSeguro(objeto) + "'.");
                }
                for (int i = 1; i <= cantidadTexto; i++)
                {
                    Effect efecto = efectosTexto[i];
                    if (efecto.Type != cdrEffectType.cdrTextOnPath) continue;
                    enTrayecto = true;
                    string nombreTrayecto = AnalizadorMasterCorel.NormalizarCodigo(ObtenerNombreSeguro(efecto.TextOnPath.Path));
                    if (nombreTrayecto == "nombre" || nombreTrayecto == "numero")
                        nombreObjeto = nombreTrayecto;
                }

                // El texto en trayecto conserva su alineación, offset y vínculo con la curva.
                if (!enTrayecto)
                {
                    double centroTextoX = objeto.CenterX;
                    double centroTextoY = objeto.CenterY;
                    objeto.Text.Story.Alignment = cdrAlignment.cdrCenterAlignment;
                    objeto.CenterX = centroTextoX;
                    objeto.CenterY = centroTextoY;
                }

                if (nombreObjeto == "nombre")
                    ReemplazarTextoConEspaciado(objeto.Text, destino.NombreVariable);
                else if (nombreObjeto == "numero")
                    ReemplazarTextoConEspaciado(objeto.Text, destino.NumeroVariable);
            }
        }

        private static bool PuedeSerTrayecto(Shape objeto)
        {
            switch (objeto.Type)
            {
                case cdrShapeType.cdrCurveShape:
                case cdrShapeType.cdrRectangleShape:
                case cdrShapeType.cdrEllipseShape:
                case cdrShapeType.cdrPolygonShape:
                    return objeto.PowerClip == null;
                default:
                    return false;
            }
        }

        private const double AltoFranjaBaseMm = 20.0;
        private const double MargenFranjaMm = 1.0;

        // Rectángulo sin borde que extiende hacia abajo el color del diseño que queda justo encima.
        // Se nombra TITHOR_DISENO_ para que "Reemplazar contenido" lo elimine junto con el diseño.
        // Candidatos de color leídos una sola vez del diseño original (coordenadas del diseño).
        private sealed class CandidatoColor
        {
            public Shape Objeto;
            public Color Color;
            public double Izq, Der, Abajo, Arriba;
        }

        private sealed class PlanFranja
        {
            public List<CandidatoColor> Candidatos = new List<CandidatoColor>();
            public Color MasBajo;
            public string Diagnostico;
        }

        private PlanFranja CrearPlanFranja(Shape diseno)
        {
            var objetos = new List<CandidatoColor>();
            var tipos = new Dictionary<string, int>(StringComparer.Ordinal);
            // El marco del PowerClip plantilla no se copia: solo su contenido.
            if (diseno.PowerClip != null)
            {
                Shapes contenido = diseno.PowerClip.Shapes;
                for (int i = 1; i <= contenido.Count; i++)
                    RecogerObjetosConRelleno(contenido[i], objetos, tipos);
            }
            else
                RecogerObjetosConRelleno(diseno, objetos, tipos);

            var plan = new PlanFranja();
            plan.Diagnostico = "objetos con relleno: " + objetos.Count +
                (tipos.Count == 0 ? "" : "; tipos encontrados: " + string.Join(", ", tipos.Select(t => t.Key + "=" + t.Value)));

            double bajoMin = double.MaxValue, anchoMax = 0;
            foreach (CandidatoColor candidato in objetos)
            {
                Shape objeto = candidato.Objeto;
                try
                {
                    candidato.Izq = objeto.LeftX; candidato.Der = objeto.RightX;
                    candidato.Abajo = objeto.BottomY; candidato.Arriba = objeto.TopY;
                }
                catch (COMException) { continue; }
                plan.Candidatos.Add(candidato);
                double ancho = candidato.Der - candidato.Izq;
                // Empate de 0,01 unidades: preferir el más ancho.
                if (candidato.Abajo < bajoMin - 0.01 || (Math.Abs(candidato.Abajo - bajoMin) <= 0.01 && ancho > anchoMax))
                {
                    plan.MasBajo = candidato.Color; bajoMin = candidato.Abajo; anchoMax = ancho;
                }
            }
            return plan;
        }

        // Elige el color que se extiende hacia la franja (x, y en coordenadas del diseño original):
        // 1) el objeto con relleno más arriba en el apilado que pasa por el punto (geometría real);
        // 2) si no, el que pasa por el punto según su recuadro;
        // 3) si nada llega al punto, el objeto con relleno que baja más (el borde inferior del diseño).
        private static Color BuscarColorEncima(PlanFranja plan, double x, double y)
        {
            CandidatoColor porRecuadro = null;
            foreach (CandidatoColor c in plan.Candidatos)
            {
                if (x < c.Izq || x > c.Der || y < c.Abajo || y > c.Arriba) continue;
                if (PuntoDentroDeForma(c.Objeto, x, y)) return c.Color;
                if (porRecuadro == null) porRecuadro = c;
            }
            return porRecuadro != null ? porRecuadro.Color : plan.MasBajo;
        }

        // Rectángulo sin borde que extiende hacia abajo el color del diseño que queda justo encima.
        // Se nombra TITHOR_DISENO_ para que "Reemplazar contenido" lo elimine junto con el diseño.
        // (xDiseno, yDiseno): el punto de muestreo ya llevado a coordenadas del diseño original.
        private void CrearFranjaInferior(Shape contenedor, PlanFranja plan, Func<double, double, double[]> aDiseno,
            string pieza, double franja, double margen)
            {
            double baseY = contenedor.CenterY - contenedor.SizeHeight / 2.0;
            double ancho = contenedor.SizeWidth;
            double centroX = contenedor.CenterX;
            double[] punto = aDiseno(centroX, baseY + franja + margen);
            Color color = BuscarColorEncima(plan, punto[0], punto[1]);

            if (color == null)
                throw new InvalidOperationException("El diseño no tiene objetos con color plano o degradado para extender en la franja de " +
                    AltoFranjaBaseMm + " mm (" + plan.Diagnostico + ").");

            // El margen cubre el borde del molde y queda oculto bajo el diseño.
            Shape rectangulo = contenedor.Layer.CreateRectangle2(
                centroX - ancho / 2.0 - margen,
                baseY - margen,
                ancho + 2.0 * margen,
                franja + 2.0 * margen);
            rectangulo.Outline.SetNoOutline();
            rectangulo.Fill.ApplyUniformFill(color);
            rectangulo.Name = "TITHOR_DISENO_FRANJA_" + (pieza ?? string.Empty).Replace(' ', '_');

            double rectX = rectangulo.CenterX;
            double rectY = rectangulo.CenterY;
            rectangulo.AddToPowerClip(contenedor, cdrTriState.cdrFalse);
            rectangulo.CenterX = rectX;
            rectangulo.CenterY = rectY;
            rectangulo.OrderToBack();
            }

        // Recorre grupos y PowerClips de arriba hacia abajo en el apilado. Omite textos (nombre y número).
        private void RecogerObjetosConRelleno(Shape objeto, List<CandidatoColor> salida, Dictionary<string, int> tipos)
            {
            if (objeto == null) return;

            if (objeto.PowerClip != null)
                {
                Shapes contenido = objeto.PowerClip.Shapes;
                for (int i = 1; i <= contenido.Count; i++)
                    RecogerObjetosConRelleno(contenido[i], salida, tipos);
                }
            else if (objeto.Type == cdrShapeType.cdrGroupShape)
                {
                for (int i = 1; i <= objeto.Shapes.Count; i++)
                    RecogerObjetosConRelleno(objeto.Shapes[i], salida, tipos);
                return;
                }

            if (objeto.Type == cdrShapeType.cdrTextShape) return;

            string tipo;
            try { tipo = objeto.Fill.Type.ToString(); }
            catch (COMException) { return; }
            int cuenta;
            tipos.TryGetValue(tipo, out cuenta);
            tipos[tipo] = cuenta + 1;

            Color color = ColorDeRelleno(objeto);
            if (color != null) salida.Add(new CandidatoColor { Objeto = objeto, Color = color });
            }

        private static bool PuntoDentroDeForma(Shape objeto, double x, double y)
            {
            try { return objeto.IsOnShape(x, y) != cdrPositionOfPointOverShape.cdrOutsideShape; }
            catch (COMException) { return false; }
            }

        private static Color ColorDeRelleno(Shape objeto)
            {
            Fill relleno;
            try { relleno = objeto.Fill; }
            catch (COMException) { return null; }

            if (relleno.Type == cdrFillType.cdrUniformFill)
                return relleno.UniformColor;

            if (relleno.Type == cdrFillType.cdrFountainFill)
                {
                // Usar el extremo del degradado que queda más abajo.
                FountainFill degradado = relleno.Fountain;
                return degradado.StartY <= degradado.EndY ? degradado.StartColor : degradado.EndColor;
                }

            return null;
            }

        private Shape CrearCopiaDiseno(Shape diseno, Action registrarCambio)
            {
            if (diseno.PowerClip == null)
                {
                Shape copia = diseno.Duplicate(0, 0);
                registrarCambio();
                return copia;
                }

            Shape marcoTemporal = diseno.Duplicate(0, 0);
            registrarCambio();
            ShapeRange contenido = marcoTemporal.PowerClip.ExtractShapes();
            marcoTemporal.Delete();

            if (contenido == null || contenido.Count == 0)
                throw new InvalidOperationException("El PowerClip plantilla no contiene objetos para copiar.");

            if (contenido.Count == 1)
                return contenido[1];

            return contenido.Group();
            }
        public int Aplicar(Document documento, Shape diseno, IList<PiezaEscalable> destinos, bool reemplazar, Action<int, int> progreso = null, VGCore.Application corelApp = null, bool validar = true)
            {
            // El lote valida todas sus tareas antes de empezar y pasa validar = false.
            if (validar)
            try { Validar(diseno, destinos, reemplazar); }
            catch (Exception ex)
            {
                throw new InvalidOperationException(ex.Message + "\n" + RegistroDiagnostico.Guardar(ex, "Escalar: validación previa"), ex);
            }

            double anchoDiseno = diseno.SizeWidth;
            double altoDiseno = diseno.SizeHeight;
            double centroDisenoX = diseno.CenterX;
            double centroDisenoY = diseno.CenterY;
            bool disenoEsPowerClip = diseno.PowerClip != null;

            string etapa = "Preparando CorelDRAW";
            string contexto = "Escalar; destinos=" + destinos.Count;
            try { if (corelApp != null) contexto += "; Corel=" + corelApp.VersionMajor; } catch { }
            string entorno = contexto;
            bool abierto = false;
            bool huboCambios = false;
            bool eventosDesactivados = false;
            bool optimizacionActivada = false;
            bool eventosOriginales = true;
            bool optimizacionOriginal = false;

            try
                {
                if (corelApp != null)
                    {
                    eventosOriginales = corelApp.EventsEnabled;
                    optimizacionOriginal = corelApp.Optimization;
                    corelApp.EventsEnabled = false;
                    eventosDesactivados = true;
                    corelApp.Optimization = true;
                    optimizacionActivada = true;
                    }

                VGCore.Application aplicacion = corelApp ?? documento.Application;
                double franjaBase = aplicacion.ConvertUnits(AltoFranjaBaseMm, cdrUnit.cdrMillimeter, documento.Unit);
                double margenFranja = aplicacion.ConvertUnits(MargenFranjaMm, cdrUnit.cdrMillimeter, documento.Unit);

                documento.BeginCommandGroup("Tithor - Escalar diseños en PowerClip");
                abierto = true;

                progreso?.Invoke(0, destinos.Count);

                // Leer el diseño original una sola vez para todos los destinos.
                etapa = "Leyendo textos del diseño";
                PlanTextos planTextos = ObtenerPlanTextos(diseno);
                PlanFranja planFranja = null;

                for (int indiceDestino = 0; indiceDestino < destinos.Count; indiceDestino++)
                    {
                    PiezaEscalable destino = destinos[indiceDestino];

                    try
                        {
                        contexto = entorno + "; destino=" + (indiceDestino + 1) + "/" + destinos.Count + "; pieza=" + destino.Pieza + "; talla=" + destino.Talla + "; fila=" + destino.FilaExcel + "; grupo=" + destino.NombreGrupo;
                        etapa = "Leyendo dimensiones del PowerClip";
                        Shape contenedor = destino.Contenedor;
                        double anchoContenedor = contenedor.SizeWidth;
                        double altoContenedor = contenedor.SizeHeight;
                        double centroX = contenedor.CenterX;
                        double franja = destino.ElevarBase ? franjaBase : 0.0;
                        bool alinearBase = destino.AlinearBase || destino.ElevarBase;
                        double altoUtil = altoContenedor - franja;
                        if (!Positivo(altoUtil))
                            throw new InvalidOperationException("El molde mide menos de " + AltoFranjaBaseMm + " mm de alto y no admite la franja inferior.");
                        // Con franja, el borde de apoyo sube 2 cm desde la base del PowerClip.
                        double bordeContenedorY = contenedor.CenterY +
                            (alinearBase ? -altoContenedor / 2.0 + franja : altoContenedor / 2.0);
                        double bordeDisenoY = centroDisenoY +
                            (alinearBase ? -altoDiseno / 2.0 : altoDiseno / 2.0);
                        double anchoFinal;
                        double altoFinal;

                        CalcularTamanoCobertura(anchoDiseno, altoDiseno, anchoContenedor, altoUtil, out anchoFinal, out altoFinal);

                        contexto += "; marco origen=" + anchoDiseno + "x" + altoDiseno + "; marco destino=" + anchoContenedor + "x" + altoContenedor;
                        etapa = "Duplicando y extrayendo la plantilla";
                        Shape copia = CrearCopiaDiseno(diseno, () => huboCambios = true);
                        etapa = "Reemplazando textos nombre/número y su formato";
                        ReemplazarVariables(copia, destino, planTextos);

                        // Conservar el desplazamiento del contenido respecto al marco de la plantilla.
                        double factorEscala = anchoFinal / anchoDiseno;
                        double centroFinalX = centroX;
                        double centroFinalY = bordeContenedorY +
                            (alinearBase ? altoFinal / 2.0 : -altoFinal / 2.0);
                        double copiaX = 0, copiaY = 0, copiaAncho = 0, copiaAlto = 0;
                        if (disenoEsPowerClip || franja > 0)
                            {
                            copiaX = copia.CenterX; copiaY = copia.CenterY;
                            copiaAncho = copia.SizeWidth; copiaAlto = copia.SizeHeight;
                            }
                        if (disenoEsPowerClip)
                            {
                            centroFinalX += (copiaX - centroDisenoX) * factorEscala;
                            centroFinalY = bordeContenedorY + (copiaY - bordeDisenoY) * factorEscala;
                            }

                        etapa = "Eliminando el diseño anterior";
                        if (reemplazar && contenedor.PowerClip != null)
                            {
                            Shapes anteriores = contenedor.PowerClip.Shapes;

                            for (int i = anteriores.Count; i >= 1; i--)
                                {
                                Shape anterior = anteriores[i];
                                if (EsDisenoAplicado(anterior)) anterior.Delete();
                                }
                            }

                        etapa = "Insertando el diseño en el PowerClip";
                        copia.AddToPowerClip(contenedor, cdrTriState.cdrTrue);
                        etapa = "Escalando el diseño";

                        if (disenoEsPowerClip)
                            {
                            copia.SetSize(copia.SizeWidth * factorEscala, copia.SizeHeight * factorEscala);
                            }
                        else
                            {
                            copia.SetSize(anchoFinal, altoFinal);
                            }

                        etapa = "Alineando y ordenando el diseño";
                        copia.CenterX = centroFinalX;
                        copia.CenterY = centroFinalY;
                        copia.Name = "TITHOR_DISENO_" + destino.Pieza.Replace(' ', '_');
                        copia.OrderToBack();

                        if (franja > 0)
                            {
                            etapa = "Creando la franja inferior de " + AltoFranjaBaseMm + " mm";
                            if (planFranja == null) planFranja = ObtenerPlanFranja(diseno);
                            // La copia escalada y el diseño original se relacionan por centro y escala.
                            double escalaX = (disenoEsPowerClip ? copiaAncho * factorEscala : anchoFinal) / copiaAncho;
                            double escalaY = (disenoEsPowerClip ? copiaAlto * factorEscala : altoFinal) / copiaAlto;
                            double finalX = centroFinalX, finalY = centroFinalY;
                            CrearFranjaInferior(contenedor, planFranja,
                                (px, py) => new[] { copiaX + (px - finalX) / escalaX, copiaY + (py - finalY) / escalaY },
                                destino.Pieza, franja, margenFranja);
                            }
                        int procesados = indiceDestino + 1;

                        if (procesados % 5 == 0 || procesados == destinos.Count)
                            progreso?.Invoke(procesados, destinos.Count);
                        }
                    catch (Exception errorDestino)
                        {
                        throw new InvalidOperationException(
                            "Falló el destino " + (indiceDestino + 1) + " de " + destinos.Count +
                            " (" + destino.Pieza + ", talla " + destino.Talla + ", fila Excel " + destino.FilaExcel + "). " +
                            "Etapa: " + etapa + ". HRESULT: 0x" + errorDestino.HResult.ToString("X8") + ". " + errorDestino.Message,
                            errorDestino
                        );
                        }
                    }

                documento.EndCommandGroup();
                abierto = false;

                return destinos.Count;
                }
            catch (Exception error)
                {
                try
                    {
                    if (abierto)
                        {
                        documento.EndCommandGroup();
                        abierto = false;
                        }

                    if (huboCambios)
                        documento.Undo();
                    }
                catch (Exception errorReversion)
                    {
                    throw new InvalidOperationException(
                        "Falló la aplicación y no se pudo confirmar la reversión. Revise el documento antes de guardar. " +
                        errorReversion.Message + "\n" + RegistroDiagnostico.Guardar(new AggregateException(error, errorReversion), contexto + "; etapa=" + etapa + "; reversión fallida"),
                        error
                    );
                    }

                throw new InvalidOperationException(
                    "No se completó la aplicación. Los cambios realizados se deshicieron. " +
                    error.Message + "\n" + RegistroDiagnostico.Guardar(error, contexto + "; etapa=" + etapa + "; reversión completada"),
                    error
                );
                }
            finally
                {
                if (corelApp != null)
                    {
                    try
                        {
                        if (optimizacionActivada)
                            corelApp.Optimization = optimizacionOriginal;
                        }
                    catch
                        {
                        }

                    try
                        {
                        if (eventosDesactivados)
                            corelApp.EventsEnabled = eventosOriginales;
                        }
                    catch
                        {
                        }

                    try
                        {
                        corelApp.ActiveWindow.Refresh();
                        }
                    catch
                        {
                        }
                    }
                }
            }
        }
}
