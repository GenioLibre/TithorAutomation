using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace TithorAutomation.Servicios
    {
    internal sealed class EstadoCorel
        {
        public bool Conectado { get; set; }

        /// <summary>No hay ningún CorelDRAW abierto. Si está abierto pero no contesta, no es una desconexión.</summary>
        public bool Desconectado { get; set; }

        /// <summary>Corel rechazó la consulta, por ejemplo por tener una ventana de diálogo abierta.</summary>
        public bool Ocupado { get; set; }

        public int Documentos { get; set; }
        public string DocumentoActivo { get; set; }

        /// <summary>Cambia cuando se abre, cierra o renombra un documento.</summary>
        public string Firma { get; set; }
        }

    /// <summary>
    /// Consulta el estado de CorelDRAW en un hilo aparte. Una llamada COM espera hasta que Corel
    /// contesta; hecha desde el formulario, congela Tithor mientras Corel esté ocupado.
    /// El hilo usa su propia referencia a Corel: una obtenida en el formulario volvería a pasar por él.
    /// </summary>
    internal sealed class VigilanteCorel
        {
        private const int LlamadaRechazada = unchecked((int)0x80010001);
        private const int ReintentarLuego = unchecked((int)0x8001010A);
        private static readonly TimeSpan EsperaNormal = TimeSpan.FromSeconds(4);

        private readonly Func<VGCore.Application> buscarCorel;
        private readonly object candado = new object();
        private readonly AutoResetEvent pedido = new AutoResetEvent(false);
        private readonly ManualResetEvent libre = new ManualResetEvent(true);
        private Thread hilo;
        private bool pendiente;
        private DateTime inicioUtc;
        private int generacion;
        private EstadoCorel ultimo;
        private bool ultimaRechazada;

        public VigilanteCorel(Func<VGCore.Application> buscarCorel)
            {
            this.buscarCorel = buscarCorel;
            }

        /// <summary>Pide una consulta nueva y vuelve enseguida. Si hay una en curso, no hace nada.</summary>
        public void Solicitar()
            {
            lock (candado)
                {
                if (pendiente) return;

                pendiente = true;
                inicioUtc = DateTime.UtcNow;
                libre.Reset();

                if (hilo == null)
                    {
                    hilo = new Thread(Trabajar) { IsBackground = true, Name = "Vigilante de CorelDRAW" };
                    hilo.SetApartmentState(ApartmentState.MTA);
                    hilo.Start();
                    }
                }

            pedido.Set();
            }

        /// <summary>Entrega el último estado una sola vez; null si todavía no hay uno nuevo.</summary>
        public EstadoCorel Tomar()
            {
            lock (candado)
                {
                EstadoCorel estado = ultimo;
                ultimo = null;
                return estado;
                }
            }

        /// <summary>La consulta en curso lleva más de lo normal sin respuesta.</summary>
        public bool SinRespuesta
            {
            get { lock (candado) return pendiente && DateTime.UtcNow - inicioUtc > EsperaNormal; }
            }

        /// <summary>Comprueba, con espera limitada, que Corel puede atender una operación.</summary>
        public bool CorelAtiende(int esperaMs)
            {
            Solicitar();
            if (!libre.WaitOne(esperaMs)) return false;
            lock (candado) return !ultimaRechazada;
            }

        /// <summary>Ignora lo consultado hasta ahora, porque el formulario acaba de cambiar la conexión.</summary>
        public void Descartar()
            {
            lock (candado)
                {
                generacion++;
                ultimo = null;
                }
            }

        private void Trabajar()
            {
            while (true)
                {
                pedido.WaitOne();

                int generacionInicial;
                lock (candado) generacionInicial = generacion;

                EstadoCorel estado;
                try { estado = Consultar(); }
                catch (Exception ex)
                    {
                    estado = new EstadoCorel { Ocupado = ex.HResult == LlamadaRechazada || ex.HResult == ReintentarLuego };
                    }

                lock (candado)
                    {
                    if (generacionInicial == generacion) ultimo = estado;
                    ultimaRechazada = estado.Ocupado;
                    pendiente = false;
                    libre.Set();
                    }
                }
            }

        private EstadoCorel Consultar()
            {
            VGCore.Application corel = null;
            VGCore.Documents documentos = null;

            try
                {
                corel = buscarCorel();
                if (corel == null)
                    return new EstadoCorel { Desconectado = !HayProcesoCorel() };

                documentos = corel.Documents;
                int cantidad = documentos.Count;
                var firma = new StringBuilder();

                for (int i = 1; i <= cantidad; i++)
                    {
                    VGCore.Document documento = documentos[i];
                    try { firma.Append(documento.FullFileName).Append('|').Append(documento.Name).Append('\n'); }
                    finally { Liberar(documento); }
                    }

                string activo = null;
                if (cantidad > 0)
                    {
                    VGCore.Document documento = corel.ActiveDocument;
                    try { activo = documento == null ? null : documento.Name; }
                    finally { Liberar(documento); }
                    }

                return new EstadoCorel { Conectado = true, Documentos = cantidad, DocumentoActivo = activo, Firma = firma.ToString() };
                }
            finally
                {
                Liberar(documentos);
                Liberar(corel);
                }
            }

        private static bool HayProcesoCorel()
            {
            Process[] procesos = Process.GetProcessesByName("CorelDRW");
            foreach (Process proceso in procesos) proceso.Dispose();
            return procesos.Length > 0;
            }

        private static void Liberar(object referencia)
            {
            if (referencia != null && Marshal.IsComObject(referencia))
                Marshal.ReleaseComObject(referencia);
            }
        }
    }
