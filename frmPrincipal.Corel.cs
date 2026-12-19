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

        private void TemporizadorCorel_Tick(object sender, EventArgs e)
            {
            if (IsDisposed || Disposing) return;

            // Los mockups solo se revisan mientras su pantalla está visible;
            // al volver a ella se revisan de inmediato (ver MostrarPanel).
            if (panelMockupsCache == null) panelMockupsCache = BuscarPanelMockups();
            if (panelMockupsCache != null && panelMockupsCache.Visible)
                RevisarDocumentoMockup();

            ActualizarEstadoCorel();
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

        private void ActualizarEstadoCorel()
            {
            try
                {
                // Si Corel se abrió después que Tithor, conectarse sin esperar a que se pulse un botón.
                if (corelApp == null)
                    corelApp = BuscarCorelAbierto();

                if (corelApp == null)
                    {
                    AsignarEtiqueta(lblEstadoCorel, "● CorelDRAW desconectado", ColorDesconectado);
                    AsignarEtiqueta(lblDocumentoActivo, "Sin conexión", lblDocumentoActivo.ForeColor);
                    return;
                    }

                int cantidadDocumentos = corelApp.Documents.Count;

                AsignarEtiqueta(lblEstadoCorel, "● CorelDRAW 2026 conectado", ColorConectado);

                if (cantidadDocumentos == 0)
                    {
                    if (documentoAnalisisColor != null || vistaPreviaActiva)
                        LimpiarResaltadoDesconectado();
                    AsignarEtiqueta(lblDocumentoActivo, "Sin documento abierto", ColorSinDocumento);
                    return;
                    }

                AsignarEtiqueta(lblDocumentoActivo, "Documento: " + corelApp.ActiveDocument.Name, ColorDocumento);
                }
            catch
                {
                corelApp = null;
                LimpiarResaltadoDesconectado();
                AsignarEtiqueta(lblEstadoCorel, "● CorelDRAW desconectado", ColorDesconectado);
                AsignarEtiqueta(lblDocumentoActivo, "Sin documento abierto", ColorSinDocumento);
                }
            }
        private VGCore.Application ObtenerCorel()
            {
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
