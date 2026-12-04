using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace TithorAutomation.Servicios
{
    // Punto en milímetros relativo a la esquina superior izquierda del recuadro de la pieza.
    // X crece hacia la derecha e Y crece hacia abajo (sentido del rollo).
    public struct PuntoMm
    {
        public PuntoMm(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double X;
        public double Y;
    }

    public sealed class PiezaAnidar
    {
        public int Orden { get; set; }
        public double Ancho { get; set; }
        public double Alto { get; set; }
        // Contornos cerrados de la pieza. Null o vacío: se usa el recuadro completo.
        public List<PuntoMm[]> Contornos { get; set; }
        public object Etiqueta { get; set; }
    }

    public sealed class ColocacionAnidada
    {
        // Esquina superior izquierda del recuadro ya orientado, en mm desde el borde izquierdo y el inicio del rollo.
        public double X { get; set; }
        public double Y { get; set; }
        public double Ancho { get; set; }
        public double Alto { get; set; }
        // Giro de 90° en sentido antihorario (igual que Shape.Rotate(90) en CorelDRAW).
        public bool Rotada { get; set; }
    }

    public sealed class ResultadoAnidado
    {
        public ResultadoAnidado()
        {
            Colocaciones = new Dictionary<PiezaAnidar, ColocacionAnidada>();
        }

        public Dictionary<PiezaAnidar, ColocacionAnidada> Colocaciones { get; private set; }
        public double AltoTotal { get; set; }
        public int Evaluaciones { get; set; }
    }

    // Anidado por forma real sobre una cuadrícula: cada pieza se convierte en celdas ocupadas
    // y se coloca en la posición más baja y luego más a la izquierda donde no toca a las demás.
    // Se prueban varios órdenes de colocación y se conserva el que gasta menos largo de rollo.
    // Sin dependencias de CorelDRAW: se puede probar por separado.
    public static class AnidadorFormas
    {
        private const double Epsilon = 1e-9;
        private const int MaxColumnas = 400;
        private const double ResolucionMinimaMm = 2.0;
        private const int MuestrasPorFila = 4;

        public static ResultadoAnidado Anidar(
            IList<PiezaAnidar> piezas,
            double anchoMaterial,
            double separacion,
            bool permitirRotacion,
            int maxEvaluaciones = 40,
            int tiempoMaximoMs = 6000,
            int semilla = 12345)
        {
            if (piezas == null) throw new ArgumentNullException(nameof(piezas));
            if (!(anchoMaterial > 0)) throw new ArgumentException("El ancho del material debe ser mayor que cero.", nameof(anchoMaterial));
            if (separacion < 0) separacion = 0;

            if (piezas.Count == 0)
                return new ResultadoAnidado();

            double resolucion = Math.Max(ResolucionMinimaMm, anchoMaterial / MaxColumnas);
            int dilatacion = separacion > 0 ? (int)Math.Ceiling(separacion / resolucion - Epsilon) : 0;
            // Una pieza puede ocupar hasta una celda parcial más allá del borde derecho.
            int limiteColumnas = (int)Math.Ceiling(anchoMaterial / resolucion) + 2;

            var preparadas = new List<PiezaPreparada>();
            foreach (PiezaAnidar pieza in piezas)
            {
                var preparada = new PiezaPreparada { Pieza = pieza };
                preparada.Normal = CrearOrientacion(pieza, false, anchoMaterial, resolucion, dilatacion);
                if (permitirRotacion)
                    preparada.Rotada = CrearOrientacion(pieza, true, anchoMaterial, resolucion, dilatacion);

                if (preparada.Normal == null && preparada.Rotada == null)
                    throw new InvalidOperationException("Una pieza no cabe en el ancho del material en ninguna orientación permitida.");

                preparada.Area = Math.Max(
                    preparada.Normal != null ? preparada.Normal.CeldasReales : 0,
                    preparada.Rotada != null ? preparada.Rotada.CeldasReales : 0);
                preparadas.Add(preparada);
            }

            var reloj = Stopwatch.StartNew();
            var aleatorio = new Random(semilla);

            var ordenes = new List<List<PiezaPreparada>>
            {
                preparadas.OrderByDescending(x => x.Area).ThenBy(x => x.Pieza.Orden).ToList(),
                preparadas.OrderByDescending(x => Math.Max(x.Pieza.Alto, x.Pieza.Ancho)).ThenBy(x => x.Pieza.Orden).ToList(),
                preparadas.OrderByDescending(x => x.Pieza.Alto).ThenBy(x => x.Pieza.Orden).ToList(),
                preparadas.OrderByDescending(x => x.Pieza.Ancho).ThenBy(x => x.Pieza.Orden).ToList(),
                preparadas.OrderBy(x => x.Pieza.Orden).ToList()
            };

            List<PiezaPreparada> mejorOrden = null;
            Distribucion mejor = null;
            int evaluaciones = 0;

            foreach (List<PiezaPreparada> orden in ordenes)
            {
                Distribucion prueba = Colocar(orden, resolucion, limiteColumnas);
                evaluaciones++;
                if (mejor == null || prueba.AltoTotal < mejor.AltoTotal - Epsilon)
                {
                    mejor = prueba;
                    mejorOrden = orden;
                }
            }

            // Búsqueda local: intercambiar o mover piezas del mejor orden y conservar mejoras.
            // Se limita por número de evaluaciones para que el análisis y la aplicación coincidan.
            while (preparadas.Count > 1 && evaluaciones < maxEvaluaciones && reloj.ElapsedMilliseconds < tiempoMaximoMs)
            {
                var vecino = new List<PiezaPreparada>(mejorOrden);
                int a = aleatorio.Next(vecino.Count);
                int b = aleatorio.Next(vecino.Count - 1);
                if (b >= a) b++;

                if (aleatorio.Next(2) == 0)
                {
                    PiezaPreparada temporal = vecino[a];
                    vecino[a] = vecino[b];
                    vecino[b] = temporal;
                }
                else
                {
                    PiezaPreparada movida = vecino[a];
                    vecino.RemoveAt(a);
                    vecino.Insert(b, movida);
                }

                Distribucion prueba = Colocar(vecino, resolucion, limiteColumnas);
                evaluaciones++;
                if (prueba.AltoTotal < mejor.AltoTotal - Epsilon)
                {
                    mejor = prueba;
                    mejorOrden = vecino;
                }
            }

            var resultado = new ResultadoAnidado { AltoTotal = mejor.AltoTotal, Evaluaciones = evaluaciones };
            foreach (KeyValuePair<PiezaAnidar, ColocacionAnidada> par in mejor.Colocaciones)
                resultado.Colocaciones[par.Key] = par.Value;
            return resultado;
        }

        // ---------------------------------------------------------------- colocación

        private static Distribucion Colocar(List<PiezaPreparada> orden, double resolucion, int limiteColumnas)
        {
            var ocupacion = new Ocupacion(limiteColumnas);
            var distribucion = new Distribucion();

            foreach (PiezaPreparada pieza in orden)
            {
                Orientacion elegida = null;
                int mejorFila = 0, mejorColumna = 0;
                double mejorBorde = double.MaxValue;

                foreach (Orientacion orientacion in new[] { pieza.Normal, pieza.Rotada })
                {
                    if (orientacion == null) continue;

                    int fila, columna;
                    BuscarPosicion(ocupacion, orientacion, out fila, out columna);
                    double borde = fila * resolucion + orientacion.AltoMm;

                    // Primero el borde inferior más alto en el rollo; luego la fila; luego la columna.
                    if (elegida == null ||
                        borde < mejorBorde - Epsilon ||
                        (Math.Abs(borde - mejorBorde) <= Epsilon && (fila < mejorFila || (fila == mejorFila && columna < mejorColumna))))
                    {
                        elegida = orientacion;
                        mejorFila = fila;
                        mejorColumna = columna;
                        mejorBorde = borde;
                    }
                }

                ocupacion.Ocupar(elegida.Reales, mejorFila, mejorColumna);
                distribucion.Colocaciones[pieza.Pieza] = new ColocacionAnidada
                {
                    X = mejorColumna * resolucion,
                    Y = mejorFila * resolucion,
                    Ancho = elegida.AnchoMm,
                    Alto = elegida.AltoMm,
                    Rotada = elegida.EsRotada
                };

                if (mejorBorde > distribucion.AltoTotal)
                    distribucion.AltoTotal = mejorBorde;
            }

            return distribucion;
        }

        private static void BuscarPosicion(Ocupacion ocupacion, Orientacion orientacion, out int filaEncontrada, out int columnaEncontrada)
        {
            var prohibidos = new List<long>();

            for (int fila = 0; ; fila++)
            {
                // Más allá de la última fila ocupada todo está libre.
                if (fila - orientacion.Dilatacion >= ocupacion.CantidadFilas)
                {
                    filaEncontrada = fila;
                    columnaEncontrada = 0;
                    return;
                }

                if (!PuedeEntrarPorAnchos(ocupacion, orientacion, fila))
                    continue;

                prohibidos.Clear();
                for (int k = 0; k < orientacion.Dilatadas.Length; k++)
                {
                    int filaRollo = fila + k - orientacion.Dilatacion;
                    if (filaRollo < 0 || filaRollo >= ocupacion.CantidadFilas) continue;

                    List<int> ocupados = ocupacion.Fila(filaRollo);
                    if (ocupados.Count == 0) continue;

                    int[] tramos = orientacion.Dilatadas[k];
                    for (int t = 0; t < tramos.Length; t += 2)
                    {
                        int inicio = tramos[t] - orientacion.Dilatacion;
                        int fin = tramos[t + 1] - orientacion.Dilatacion;
                        for (int o = 0; o < ocupados.Count; o += 2)
                        {
                            int desde = ocupados[o] - fin;
                            int hasta = ocupados[o + 1] - inicio;
                            if (hasta < 0 || desde > orientacion.ColumnaMaxima) continue;
                            prohibidos.Add(Empaquetar(desde, hasta));
                        }
                    }
                }

                int columna = PrimeraColumnaLibre(prohibidos, orientacion.ColumnaMaxima);
                if (columna >= 0)
                {
                    filaEncontrada = fila;
                    columnaEncontrada = columna;
                    return;
                }
            }
        }

        // Descarte rápido: cada tramo real de la pieza necesita un hueco libre al menos así de ancho.
        private static bool PuedeEntrarPorAnchos(Ocupacion ocupacion, Orientacion orientacion, int fila)
        {
            for (int k = 0; k < orientacion.TramoMaximoReal.Length; k++)
            {
                int filaRollo = fila + k;
                if (filaRollo >= ocupacion.CantidadFilas) return true;
                if (ocupacion.HuecoMaximo(filaRollo) < orientacion.TramoMaximoReal[k]) return false;
            }
            return true;
        }

        private static long Empaquetar(int desde, int hasta)
        {
            return ((long)desde << 32) | (uint)hasta;
        }

        private static int PrimeraColumnaLibre(List<long> prohibidos, int columnaMaxima)
        {
            if (columnaMaxima < 0) return -1;
            if (prohibidos.Count == 0) return 0;

            prohibidos.Sort();
            int candidata = 0;
            foreach (long valor in prohibidos)
            {
                int desde = (int)(valor >> 32);
                int hasta = (int)(uint)(valor & 0xFFFFFFFF);
                if (desde > candidata) break;
                if (hasta + 1 > candidata) candidata = hasta + 1;
                if (candidata > columnaMaxima) return -1;
            }
            return candidata <= columnaMaxima ? candidata : -1;
        }

        // ---------------------------------------------------------------- preparación de cada pieza

        private static Orientacion CrearOrientacion(PiezaAnidar pieza, bool rotada, double anchoMaterial, double resolucion, int dilatacion)
        {
            double ancho = rotada ? pieza.Alto : pieza.Ancho;
            double alto = rotada ? pieza.Ancho : pieza.Alto;
            if (!(ancho > 0) || !(alto > 0)) return null;

            int columnaMaxima = (int)Math.Floor((anchoMaterial - ancho) / resolucion + Epsilon);
            if (columnaMaxima < 0) return null;

            int columnas = Math.Max(1, (int)Math.Ceiling(ancho / resolucion - Epsilon));
            int filas = Math.Max(1, (int)Math.Ceiling(alto / resolucion - Epsilon));
            bool[,] mascara = new bool[filas, columnas];

            List<PuntoMm[]> contornos = TransformarContornos(pieza, rotada);
            if (contornos.Count == 0)
            {
                for (int f = 0; f < filas; f++)
                    for (int c = 0; c < columnas; c++)
                        mascara[f, c] = true;
            }
            else
            {
                foreach (PuntoMm[] contorno in contornos)
                    Rasterizar(contorno, mascara, resolucion);
            }

            int[][] reales = TramosDeMascara(mascara);
            var orientacion = new Orientacion
            {
                EsRotada = rotada,
                AnchoMm = ancho,
                AltoMm = alto,
                ColumnaMaxima = columnaMaxima,
                Dilatacion = dilatacion,
                Reales = reales,
                Dilatadas = Dilatar(reales, dilatacion),
                TramoMaximoReal = reales.Select(TramoMaximo).ToArray()
            };

            foreach (int[] fila in reales)
                for (int t = 0; t < fila.Length; t += 2)
                    orientacion.CeldasReales += fila[t + 1] - fila[t] + 1;

            return orientacion;
        }

        private static List<PuntoMm[]> TransformarContornos(PiezaAnidar pieza, bool rotada)
        {
            var salida = new List<PuntoMm[]>();
            if (pieza.Contornos == null) return salida;

            foreach (PuntoMm[] contorno in pieza.Contornos)
            {
                if (contorno == null || contorno.Length < 3) continue;
                var puntos = new PuntoMm[contorno.Length];
                for (int i = 0; i < contorno.Length; i++)
                {
                    PuntoMm p = contorno[i];
                    // Giro antihorario de 90° con Y hacia abajo: (x, y) -> (y, ancho - x).
                    puntos[i] = rotada ? new PuntoMm(p.Y, pieza.Ancho - p.X) : p;
                }
                salida.Add(puntos);
            }
            return salida;
        }

        // Rasterizado conservador: marca toda celda que el contorno toca o cubre.
        private static void Rasterizar(PuntoMm[] contorno, bool[,] mascara, double resolucion)
        {
            int filas = mascara.GetLength(0);
            int columnas = mascara.GetLength(1);

            // Bordes: recorrer cada lado en pasos menores que una celda.
            for (int i = 0; i < contorno.Length; i++)
            {
                PuntoMm a = contorno[i];
                PuntoMm b = contorno[(i + 1) % contorno.Length];
                double largo = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                int pasos = Math.Max(1, (int)Math.Ceiling(largo / (resolucion * 0.5)));
                for (int s = 0; s <= pasos; s++)
                {
                    double t = (double)s / pasos;
                    Marcar(mascara, a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, resolucion, filas, columnas);
                }
            }

            // Interior: varias líneas horizontales por fila con la regla par-impar.
            var cortes = new List<double>();
            for (int f = 0; f < filas; f++)
            {
                for (int m = 0; m <= MuestrasPorFila; m++)
                {
                    double y = (f + (double)m / MuestrasPorFila) * resolucion;
                    if (m == MuestrasPorFila) y -= Epsilon;
                    if (m == 0) y += Epsilon;

                    cortes.Clear();
                    for (int i = 0; i < contorno.Length; i++)
                    {
                        PuntoMm a = contorno[i];
                        PuntoMm b = contorno[(i + 1) % contorno.Length];
                        if ((a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y))
                            cortes.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                    }

                    if (cortes.Count < 2) continue;
                    cortes.Sort();
                    for (int i = 0; i + 1 < cortes.Count; i += 2)
                    {
                        int desde = Limitar((int)Math.Floor(cortes[i] / resolucion), columnas);
                        int hasta = Limitar((int)Math.Floor(cortes[i + 1] / resolucion), columnas);
                        for (int c = desde; c <= hasta; c++)
                            mascara[f, c] = true;
                    }
                }
            }
        }

        private static void Marcar(bool[,] mascara, double x, double y, double resolucion, int filas, int columnas)
        {
            int c = Limitar((int)Math.Floor(x / resolucion), columnas);
            int f = Limitar((int)Math.Floor(y / resolucion), filas);
            mascara[f, c] = true;
        }

        private static int Limitar(int valor, int cantidad)
        {
            return valor < 0 ? 0 : valor >= cantidad ? cantidad - 1 : valor;
        }

        // Convierte cada fila de la máscara en pares [inicio, fin] de columnas ocupadas.
        private static int[][] TramosDeMascara(bool[,] mascara)
        {
            int filas = mascara.GetLength(0);
            int columnas = mascara.GetLength(1);
            var salida = new int[filas][];
            var tramos = new List<int>();

            for (int f = 0; f < filas; f++)
            {
                tramos.Clear();
                int inicio = -1;
                for (int c = 0; c <= columnas; c++)
                {
                    bool ocupada = c < columnas && mascara[f, c];
                    if (ocupada && inicio < 0) inicio = c;
                    else if (!ocupada && inicio >= 0)
                    {
                        tramos.Add(inicio);
                        tramos.Add(c - 1);
                        inicio = -1;
                    }
                }
                salida[f] = tramos.ToArray();
            }
            return salida;
        }

        // Ensancha la pieza "dilatacion" celdas en todas direcciones para respetar la separación.
        // Las filas y columnas resultantes están desplazadas +dilatacion respecto a las reales.
        private static int[][] Dilatar(int[][] reales, int dilatacion)
        {
            if (dilatacion <= 0) return reales;

            int filas = reales.Length + 2 * dilatacion;
            var salida = new int[filas][];
            var tramos = new List<KeyValuePair<int, int>>();

            for (int f = 0; f < filas; f++)
            {
                tramos.Clear();
                int origenDesde = Math.Max(0, f - 2 * dilatacion);
                int origenHasta = Math.Min(reales.Length - 1, f);
                for (int o = origenDesde; o <= origenHasta; o++)
                {
                    int[] fila = reales[o];
                    for (int t = 0; t < fila.Length; t += 2)
                        tramos.Add(new KeyValuePair<int, int>(fila[t], fila[t + 1] + 2 * dilatacion));
                }
                salida[f] = Unir(tramos);
            }
            return salida;
        }

        private static int[] Unir(List<KeyValuePair<int, int>> tramos)
        {
            if (tramos.Count == 0) return new int[0];
            tramos.Sort((a, b) => a.Key.CompareTo(b.Key));
            var salida = new List<int>();
            int inicio = tramos[0].Key, fin = tramos[0].Value;
            for (int i = 1; i < tramos.Count; i++)
            {
                if (tramos[i].Key <= fin + 1)
                {
                    if (tramos[i].Value > fin) fin = tramos[i].Value;
                }
                else
                {
                    salida.Add(inicio);
                    salida.Add(fin);
                    inicio = tramos[i].Key;
                    fin = tramos[i].Value;
                }
            }
            salida.Add(inicio);
            salida.Add(fin);
            return salida.ToArray();
        }

        private static int TramoMaximo(int[] fila)
        {
            int maximo = 0;
            for (int t = 0; t < fila.Length; t += 2)
                maximo = Math.Max(maximo, fila[t + 1] - fila[t] + 1);
            return maximo;
        }

        // ---------------------------------------------------------------- tipos internos

        private sealed class PiezaPreparada
        {
            public PiezaAnidar Pieza;
            public Orientacion Normal;
            public Orientacion Rotada;
            public int Area;
        }

        private sealed class Orientacion
        {
            public bool EsRotada;
            public double AnchoMm;
            public double AltoMm;
            public int ColumnaMaxima;
            public int Dilatacion;
            public int[][] Reales;
            public int[][] Dilatadas;
            public int[] TramoMaximoReal;
            public int CeldasReales;
        }

        private sealed class Distribucion
        {
            public readonly Dictionary<PiezaAnidar, ColocacionAnidada> Colocaciones = new Dictionary<PiezaAnidar, ColocacionAnidada>();
            public double AltoTotal;
        }

        // Celdas ocupadas del rollo: por fila, pares [inicio, fin] ordenados y sin solapes.
        private sealed class Ocupacion
        {
            private readonly List<List<int>> filas = new List<List<int>>();
            private readonly List<int> huecos = new List<int>();
            private readonly int limite;

            public Ocupacion(int limiteColumnas)
            {
                limite = limiteColumnas;
            }

            public int CantidadFilas { get { return filas.Count; } }

            public List<int> Fila(int indice)
            {
                return filas[indice];
            }

            // Hueco libre más ancho de la fila, contando desde la columna 0 hasta el final.
            public int HuecoMaximo(int indice)
            {
                return huecos[indice];
            }

            public void Ocupar(int[][] tramos, int filaInicial, int columna)
            {
                for (int k = 0; k < tramos.Length; k++)
                {
                    int indice = filaInicial + k;
                    while (filas.Count <= indice)
                    {
                        filas.Add(new List<int>());
                        huecos.Add(limite);
                    }

                    int[] fila = tramos[k];
                    if (fila.Length == 0) continue;

                    var todos = new List<KeyValuePair<int, int>>();
                    List<int> actuales = filas[indice];
                    for (int i = 0; i < actuales.Count; i += 2)
                        todos.Add(new KeyValuePair<int, int>(actuales[i], actuales[i + 1]));
                    for (int t = 0; t < fila.Length; t += 2)
                        todos.Add(new KeyValuePair<int, int>(fila[t] + columna, fila[t + 1] + columna));

                    filas[indice] = new List<int>(Unir(todos));
                    huecos[indice] = CalcularHueco(filas[indice]);
                }
            }

            private int CalcularHueco(List<int> ocupados)
            {
                if (ocupados.Count == 0) return limite;
                int maximo = ocupados[0];
                for (int i = 2; i < ocupados.Count; i += 2)
                    maximo = Math.Max(maximo, ocupados[i] - ocupados[i - 1] - 1);
                return Math.Max(maximo, limite - 1 - ocupados[ocupados.Count - 1]);
            }
        }
    }
}
