using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using TithorAutomation.Datos;
using TithorAutomation.Servicios;

namespace TithorAutomation
{
    internal static class Program
    {
        /// <summary>
        /// Punto de entrada principal para la aplicación.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Registrar en el log cualquier error que no capture el propio formulario.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, e) => MostrarErrorNoControlado(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
                RegistroDiagnostico.Guardar(
                    e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject)),
                    "Excepción no controlada (cierre de la aplicación)");

            try
            {
                RegistroDiagnostico.LimpiarAntiguos();
            }
            catch
            {
            }

            try
            {
                BaseDatos.Inicializar();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo inicializar la base de datos.\n\n" +
                    ex.Message,
                    "Tithor Automation",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );

                return;
            }

            Application.Run(new frmPrincipal());
        }

        private static void MostrarErrorNoControlado(Exception error)
        {
            string registro = RegistroDiagnostico.Guardar(error, "Excepción no controlada en la interfaz");

            try
            {
                MessageBox.Show(
                    "Ocurrió un error inesperado.\n\n" +
                    error.Message + "\n\n" + registro,
                    "Tithor Automation",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
            catch
            {
            }
        }
    }
}
