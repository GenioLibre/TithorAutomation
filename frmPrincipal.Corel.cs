using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Text;
using VGCore;
using System.Diagnostics;
using System.IO;
using TithorAutomation.Datos;
using TithorAutomation.Modelos;
using TithorAutomation.Servicios;
using System.Security.Cryptography;

namespace TithorAutomation
    {
    public partial class frmPrincipal
        {
        private System.Windows.Forms.Panel panelMockupsCache;
        private readonly VigilanteCorel vigilanteCorel = new VigilanteCorel(BuscarCorelAbierto);
        private string firmaMockupsRevisada;

        private void TemporizadorCorel_Tick(object sender, EventArgs e)
            {
            if (IsDisposed || Disposing) return;

            // El estado se consulta en otro hilo: aquí solo se muestra lo último que contestó Corel.
            EstadoCorel estado = vigilanteCorel.Tomar();
            if (estado != null)
                AplicarEstadoCorel(estado);
            else if (vigilanteCorel.SinRespuesta)
                MostrarCorelOcupado();

            vigilanteCorel.Solicitar();
            }

        private static readonly System.Drawing.Color ColorConectado = System.Drawing.Color.FromArgb(46, 166, 111);
        private static readonly System.Drawing.Color ColorDesconectado = System.Drawing.Color.FromArgb(217, 83, 79);
        private static readonly System.Drawing.Color ColorSinDocumento = System.Drawing.Color.FromArgb(105, 112, 137);
        private static readonly System.Drawing.Color ColorDocumento = System.Drawing.Color.FromArgb(44, 49, 82);

        // Asignar solo si cambió: evita repintar las etiquetas en cada revisión.
        private static void AsignarEtiqueta(System.Windows.Forms.Label etiqueta, string texto, System.Drawing.Color color)
            {
            if (etiqueta.Text != texto) etiqueta.Text = texto;
            if (etiqueta.ForeColor != color) etiqueta.ForeColor = color;
            }

        private void MostrarCorelOcupado()
            {
            AsignarEtiqueta(lblEstadoCorel, "● CorelDRAW ocupado", ColorSinDocumento);
            }

        private void AplicarEstadoCorel(EstadoCorel estado)
            {
            if (estado.Ocupado)
                {
                MostrarCorelOcupado();
                return;
                }

            if (!estado.Conectado)
                {
                // Corel abierto pero todavía sin contestar: conservar la conexión y el análisis.
                if (!estado.Desconectado && corelApp != null)
                    return;

                if (corelApp != null)
                    {
                    corelApp = null;
                    LimpiarResaltadoDesconectado();
                    }

                RevisarMockupsSiCambio("");
                AsignarEtiqueta(lblEstadoCorel, "● CorelDRAW desconectado", ColorDesconectado);
                AsignarEtiqueta(lblDocumentoActivo, "Sin conexión", ColorSinDocumento);
                return;
                }

            RevisarMockupsSiCambio(estado.Firma);
            AsignarEtiqueta(lblEstadoCorel, "● CorelDRAW 2026 conectado", ColorConectado);

            if (estado.Documentos == 0)
                {
                if (documentoAnalisisColor != null || vistaPreviaActiva)
                    LimpiarResaltadoDesconectado();
                AsignarEtiqueta(lblDocumentoActivo, "Sin documento abierto", ColorSinDocumento);
                return;
                }

            AsignarEtiqueta(lblDocumentoActivo, "Documento: " + estado.DocumentoActivo, ColorDocumento);
            }

        // Comparar los mockups sí llama a Corel desde el formulario: hacerlo solo con su
        // pantalla visible y cuando cambió la lista de documentos abiertos.
        private void RevisarMockupsSiCambio(string firma)
            {
            if (panelMockupsCache == null) panelMockupsCache = BuscarPanelMockups();
            if (panelMockupsCache == null || !panelMockupsCache.Visible || firma == firmaMockupsRevisada) return;
            if (RevisarDocumentoMockup()) firmaMockupsRevisada = firma;
            }

        private VGCore.Application ObtenerCorel()
            {
            // Con una ventana de diálogo abierta o una tarea en curso, Corel no contesta y Tithor
            // quedaría congelado esperándolo: mejor avisar.
            if (!vigilanteCorel.CorelAtiende(5000))
                throw new InvalidOperationException(
                    "CorelDRAW está ocupado. Cierre las ventanas abiertas en CorelDRAW o espere a que termine, y vuelva a intentarlo.");

            // Lo consultado antes de esta operación puede quedar viejo cuando termine.
            vigilanteCorel.Descartar();

            try
                {
                if (corelApp != null)
                    {
                    int documentos = corelApp.Documents.Count;
                    return corelApp;
                    }
                }
            catch
                {
                corelApp = null;
                LimpiarResaltadoDesconectado();
                }

            corelApp = BuscarCorelAbierto();

            if (corelApp == null)
                {
                Type tipoCorel = null;

                foreach (string progId in ProgIdsCorel)
                    {
                    tipoCorel = Type.GetTypeFromProgID(progId, false);
                    if (tipoCorel != null) break;
                    }

                if (tipoCorel == null)
                    throw new InvalidOperationException("No se encontró CorelDRAW instalado en este equipo.");

                corelApp = (VGCore.Application)Activator.CreateInstance(tipoCorel);
                }

            corelApp.Visible = true;

            return corelApp;
            }

        // Primero la versión con la que se compiló Tithor (2026 = 27); después la última instalada,
        // para que una actualización de Corel no deje a Tithor sin conexión.
        private static readonly string[] ProgIdsCorel = { "CorelDRAW.Application.27", "CorelDRAW.Application" };

        // Solo se une a un Corel ya abierto; nunca lo inicia.
        private static VGCore.Application BuscarCorelAbierto()
            {
            foreach (string progId in ProgIdsCorel)
                {
                try
                    {
                    VGCore.Application abierto =
                        System.Runtime.InteropServices.Marshal.GetActiveObject(progId) as VGCore.Application;
                    if (abierto != null)
                        return abierto;
                    }
                catch
                    {
                    }
                }

            return null;
            }
        }
    }
