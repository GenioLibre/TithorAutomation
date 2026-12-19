using System;

namespace TithorAutomation.Servicios
    {
    /// <summary>
    /// Desactiva eventos y redibujo de CorelDRAW mientras dura una operación pesada
    /// y al terminar devuelve los valores que tenía antes. Usar con using o Dispose en un finally.
    /// </summary>
    internal sealed class SesionCorel : IDisposable
        {
        private readonly VGCore.Application corel;
        private readonly bool eventosOriginales;
        private readonly bool optimizacionOriginal;
        private bool eventosCambiados;
        private bool optimizacionCambiada;
        private bool terminada;

        private SesionCorel(VGCore.Application corel)
            {
            this.corel = corel;

            if (corel == null)
                return;

            eventosOriginales = corel.EventsEnabled;
            optimizacionOriginal = corel.Optimization;

            try
                {
                corel.EventsEnabled = false;
                eventosCambiados = true;
                corel.Optimization = true;
                optimizacionCambiada = true;
                }
            catch
                {
                Dispose();
                throw;
                }
            }

        /// <summary>Con corel nulo no cambia nada; así los llamadores no necesitan comprobarlo.</summary>
        public static SesionCorel Iniciar(VGCore.Application corel)
            {
            return new SesionCorel(corel);
            }

        public void Dispose()
            {
            if (terminada || corel == null)
                return;

            terminada = true;

            if (optimizacionCambiada)
                {
                try { corel.Optimization = optimizacionOriginal; } catch { }
                }

            if (eventosCambiados)
                {
                try { corel.EventsEnabled = eventosOriginales; } catch { }
                }

            // Con la optimización activa Corel no redibuja: mostrar el resultado final.
            try { corel.Refresh(); } catch { }
            try { corel.ActiveWindow.Refresh(); } catch { }
            }
        }
    }
