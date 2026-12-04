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
        private class ColorDetectado
            {
            public int C { get; set; }
            public int M { get; set; }
            public int Y { get; set; }
            public int K { get; set; }

            public bool TieneTrazo { get; set; }

            public int Apariciones { get; set; }

            public bool TieneUniforme { get; set; }
            public bool TieneDegradado { get; set; }

            public List<VGCore.Color> Referencias { get; } =
                new List<VGCore.Color>();

            public string Clave
                {
                get
                    {
                    return $"C{C}_M{M}_Y{Y}_K{K}";
                    }
                }

            public string Tipo
                {
                get
                    {
                    List<string> tipos = new List<string>();

                    if (TieneUniforme)
                        tipos.Add("Relleno uniforme");

                    if (TieneDegradado)
                        tipos.Add("Degradado");

                    if (TieneTrazo)
                        tipos.Add("Trazo");

                    return string.Join(" / ", tipos);
                    }
                }
            }
        private void ConfigurarTabla()
            {
            dgvColores.SelectionChanged += dgvColores_SelectionChanged;
            Deactivate += frmPrincipal_DesactivarResaltado;

            // Validación de los valores CMYK editables
            colCNuevo.ValueType = typeof(int);
            colMNuevo.ValueType = typeof(int);
            colYNuevo.ValueType = typeof(int);
            colKNuevo.ValueType = typeof(int);

            colCNuevo.MaxInputLength = 3;
            colMNuevo.MaxInputLength = 3;
            colYNuevo.MaxInputLength = 3;
            colKNuevo.MaxInputLength = 3;

            // Columnas que el usuario no puede modificar
            colMuestra.ReadOnly = true;
            colCmykOriginal.ReadOnly = true;
            colApariciones.ReadOnly = true;
            colTipo.ReadOnly = true;

            // Comportamiento general
            dgvColores.AllowUserToAddRows = false;
            dgvColores.AllowUserToDeleteRows = false;
            dgvColores.AllowUserToResizeRows = false;

            dgvColores.RowHeadersVisible = false;
            dgvColores.MultiSelect = false;

            dgvColores.SelectionMode =
                DataGridViewSelectionMode.FullRowSelect;

            dgvColores.Anchor =
                AnchorStyles.Top |
                AnchorStyles.Bottom |
                AnchorStyles.Left |
                AnchorStyles.Right;

            // Todas las columnas se adaptan proporcionalmente
            dgvColores.AutoSizeColumnsMode =
                DataGridViewAutoSizeColumnsMode.Fill;

            ConfigurarColumnaPantone(
                colMuestra,
                "Muestra",
                8F,
                85
            );

            ConfigurarColumnaPantone(
                colCmykOriginal,
                "CMYK original",
                18F,
                130
            );

            ConfigurarColumnaPantone(
                colCNuevo,
                "C",
                8F,
                65
            );

            ConfigurarColumnaPantone(
                colMNuevo,
                "M",
                8F,
                65
            );

            ConfigurarColumnaPantone(
                colYNuevo,
                "Y",
                8F,
                65
            );

            ConfigurarColumnaPantone(
                colKNuevo,
                "K",
                8F,
                65
            );

            ConfigurarColumnaPantone(
                colApariciones,
                "Apariciones",
                12F,
                100
            );

            ConfigurarColumnaPantone(
                colTipo,
                "Tipo",
                30F,
                140
            );

            // Encabezados centrados
            colMuestra.HeaderCell.Style.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colCNuevo.HeaderCell.Style.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colMNuevo.HeaderCell.Style.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colYNuevo.HeaderCell.Style.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colKNuevo.HeaderCell.Style.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colApariciones.HeaderCell.Style.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            // Contenido centrado
            colMuestra.DefaultCellStyle.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colCNuevo.DefaultCellStyle.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colMNuevo.DefaultCellStyle.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colYNuevo.DefaultCellStyle.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colKNuevo.DefaultCellStyle.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            colApariciones.DefaultCellStyle.Alignment =
                DataGridViewContentAlignment.MiddleCenter;

            // Apariencia de la muestra de color
            DataGridViewImageColumn columnaImagen =
                colMuestra as DataGridViewImageColumn;

            if (columnaImagen != null)
                {
                columnaImagen.ImageLayout =
                    DataGridViewImageCellLayout.Zoom;
                }
            }
        private void ConfigurarColumnaPantone(DataGridViewColumn columna, string titulo, float proporcion, int anchoMinimo)
            {
            columna.HeaderText = titulo;

            columna.AutoSizeMode =
                DataGridViewAutoSizeColumnMode.Fill;

            columna.FillWeight = proporcion;
            columna.MinimumWidth = anchoMinimo;

            columna.SortMode =
                DataGridViewColumnSortMode.NotSortable;
            }
        private void btnAnalizar_Click(object sender, EventArgs e)
            {
            if (vistaPreviaActiva)
                {
                RestaurarVistaPrevia();

                if (vistaPreviaActiva)
                    return;
                }

            ReiniciarAnalisis();

            prgProceso.Style = ProgressBarStyle.Marquee;
            lblEstadoProceso.Text = "Analizando selección...";

            try
                {
                VGCore.Application corel = ObtenerCorel();

                if (corel.Documents.Count == 0)
                    {
                    MessageBox.Show(this, 
                        "No hay ningún documento abierto en CorelDRAW.",
                        "Tithor Automation",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );

                    lblEstadoProceso.Text =
                        "No hay ningún documento abierto";

                    return;
                    }

                VGCore.ShapeRange seleccion =
                    corel.ActiveSelectionRange;

                if (seleccion == null || seleccion.Count == 0)
                    {
                    MessageBox.Show(this, 
                        "Seleccione uno o más objetos en CorelDRAW.",
                        "Tithor Automation",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );

                    lblEstadoProceso.Text =
                        "No hay objetos seleccionados";

                    return;
                    }

                documentoAnalisisColor = corel.ActiveDocument;
                for (int i = 1; i <= seleccion.Count; i++)
                    {
                    AnalizarObjeto(seleccion[i]);
                    }

                MostrarColoresEnTabla();
                ActualizarContadores();
                MostrarAdvertenciaGruposComplejos();

                btnVistaPrevia.Enabled =
                    coloresDetectados.Count > 0;

                btnAplicar.Enabled =
                    coloresDetectados.Count > 0;

                lblEstadoProceso.Text =
                    $"Análisis terminado: " +
                    $"{coloresDetectados.Count} colores únicos, " +
                    $"{gruposComplejosEncontrados} grupos complejos";
                }
            catch (Exception ex)
                {
                lblEstadoProceso.Text =
                    "Error durante el análisis";

                MessageBox.Show(this, 
                    $"Tipo: {ex.GetType().FullName}\n" +
                    $"Código: 0x{ex.HResult:X8}\n\n" +
                    ex.Message,
                    "Error de análisis",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
                }
            finally
                {
                prgProceso.Style = ProgressBarStyle.Blocks;
                prgProceso.Value = 0;
                }
            }
        private void ReiniciarAnalisis()
            {
            documentoAnalisisColor = null;
            LiberarMuestrasAnteriores();

            dgvColores.Rows.Clear();
            coloresDetectados.Clear();
            objetosParaCambios.Clear();
            nombresGruposComplejos.Clear();

            objetosAnalizados = 0;
            degradadosEncontrados = 0;
            objetosIgnorados = 0;
            gruposComplejosEncontrados = 0;

            lblObjetosCantidad.Text = "0";
            lblColoresCantidad.Text = "0";
            lblDegradadosCantidad.Text = "0";
            lblIgnoradosCantidad.Text = "0";

            btnVistaPrevia.Enabled = false;
            btnAplicar.Enabled = false;
            }
        private void AnalizarObjeto(VGCore.Shape objeto)
            {
            if (objeto == null)
                return;

            objetosAnalizados++;

            try
                {
                if (objeto.Type ==
                    VGCore.cdrShapeType.cdrBitmapShape)
                    {
                    objetosIgnorados++;
                    return;
                    }

                if (!objetosParaCambios.Contains(objeto))
                    {
                    objetosParaCambios.Add(objeto);
                    }

                if (objeto.Type ==
                    VGCore.cdrShapeType.cdrGroupShape)
                    {
                    // El grupo se analiza como un solo conjunto.
                    // No se recorren sus objetos internos.
                    AnalizarGrupoComoConjunto(objeto);
                    return;
                    }

                AnalizarRelleno(objeto);

                if (chkIncluirTrazos.Checked)
                    {
                    AnalizarTrazo(objeto);
                    }

                // Los PowerClips sí se recorren.
                AnalizarPowerClip(objeto);
                }
            catch
                {
                objetosIgnorados++;
                }
            }
        private void AnalizarPropiedadesGeneralesDelGrupo(VGCore.Shape grupo)
            {
            bool propiedadEncontrada = false;

            try
                {
                VGCore.Fill relleno = grupo.Fill;

                if (relleno != null &&
                    relleno.Type ==
                    VGCore.cdrFillType.cdrUniformFill)
                    {
                    RegistrarColor(
                        relleno.UniformColor,
                        false
                    );

                    propiedadEncontrada = true;
                    }
                }
            catch
                {
                }

            if (chkIncluirTrazos.Checked)
                {
                try
                    {
                    VGCore.Outline trazo =
                        grupo.Outline;

                    if (trazo != null &&
                        trazo.Type !=
                        VGCore.cdrOutlineType.cdrNoOutline)
                        {
                        RegistrarColor(
                            trazo.Color,
                            false,
                            true
                        );

                        propiedadEncontrada = true;
                        }
                    }
                catch
                    {
                    }
                }

            if (!propiedadEncontrada)
                {
                RegistrarGrupoComplejo(
                    grupo,
                    "CorelDRAW no devolvió una propiedad común editable"
                );
                }
            }
        private void AnalizarGrupoComoConjunto(VGCore.Shape grupo)
            {
            try
                {
                bool tieneRellenoComun = false;
                bool tieneTrazoComun = false;
                bool posibleGrupoMixto = false;

                // =====================================================
                // RELLENO GENERAL DEL GRUPO
                // =====================================================

                VGCore.Fill relleno = grupo.Fill;

                if (relleno != null)
                    {
                    if (relleno.Type ==
                        VGCore.cdrFillType.cdrUniformFill)
                        {
                        if (EsColorBlanco(
                            relleno.UniformColor))
                            {
                            // Corel suele mostrar blanco cuando
                            // un grupo contiene varios colores.
                            if (grupo.Shapes.Count > 1)
                                {
                                posibleGrupoMixto = true;
                                }
                            else
                                {
                                tieneRellenoComun = true;
                                }
                            }
                        else
                            {
                            tieneRellenoComun = true;
                            }
                        }
                    else if (relleno.Type ==
                             VGCore.cdrFillType.cdrFountainFill)
                        {
                        tieneRellenoComun = true;
                        }
                    else if (relleno.Type !=
                             VGCore.cdrFillType.cdrNoFill)
                        {
                        posibleGrupoMixto = true;
                        }
                    }

                // =====================================================
                // TRAZO GENERAL DEL GRUPO
                // =====================================================

                if (chkIncluirTrazos.Checked)
                    {
                    VGCore.Outline trazo =
                        grupo.Outline;

                    if (trazo != null &&
                        trazo.Type !=
                        VGCore.cdrOutlineType.cdrNoOutline)
                        {
                        tieneTrazoComun = true;
                        }
                    }

                // Si Corel devuelve blanco y tampoco existe
                // un trazo común, lo tratamos como grupo mixto.
                if (posibleGrupoMixto &&
                    !tieneTrazoComun)
                    {
                    RegistrarGrupoComplejo(
                        grupo,
                        "CorelDRAW muestra blanco como propiedad general. " +
                        "El grupo puede contener varios colores."
                    );

                    return;
                    }

                // =====================================================
                // REGISTRAR PROPIEDADES COMUNES
                // =====================================================

                if (tieneRellenoComun)
                    {
                    AnalizarRelleno(grupo);
                    }

                if (tieneTrazoComun)
                    {
                    AnalizarTrazo(grupo);
                    }

                if (!tieneRellenoComun &&
                    !tieneTrazoComun)
                    {
                    RegistrarGrupoComplejo(
                        grupo,
                        "No se encontró un relleno o trazo común"
                    );
                    }
                }
            catch (Exception ex)
                {
                RegistrarGrupoComplejo(
                    grupo,
                    "CorelDRAW no pudo determinar una propiedad común: " +
                    ex.Message
                );
                }
            }
        private bool EsColorBlanco(VGCore.Color colorOriginal)
            {
            if (colorOriginal == null)
                return false;

            try
                {
                VGCore.Color copia =
                    corelApp.CreateColor();

                copia.CopyAssign(colorOriginal);
                copia.ConvertToCMYK();

                return
                    copia.CMYKCyan == 0 &&
                    copia.CMYKMagenta == 0 &&
                    copia.CMYKYellow == 0 &&
                    copia.CMYKBlack == 0;
                }
            catch
                {
                return false;
                }
            }
        private void AnalizarPowerClip(VGCore.Shape contenedor)
            {
            try
                {
                VGCore.PowerClip powerClip =
                    contenedor.PowerClip;

                if (powerClip == null)
                    return;

                VGCore.Shapes contenido =
                    powerClip.Shapes;

                if (contenido == null ||
                    contenido.Count == 0)
                    {
                    return;
                    }

                for (int i = 1;
                     i <= contenido.Count;
                     i++)
                    {
                    AnalizarObjeto(contenido[i]);
                    }
                }
            catch
                {
                // El objeto no contiene un PowerClip.
                }
            }
        private void AnalizarRelleno(VGCore.Shape objeto)
            {
            try
                {
                VGCore.Fill relleno = objeto.Fill;

                if (relleno == null)
                    {
                    objetosIgnorados++;
                    return;
                    }

                switch (relleno.Type)
                    {
                    case VGCore.cdrFillType.cdrUniformFill:

                        RegistrarColor(
                            relleno.UniformColor,
                            false
                        );

                        break;

                    case VGCore.cdrFillType.cdrFountainFill:

                        degradadosEncontrados++;

                        // Color inicial del degradado.
                        RegistrarColor(
                            relleno.Fountain.StartColor,
                            true
                        );

                        // Todos los nodos intermedios.
                        VGCore.FountainColors nodos =
                            relleno.Fountain.Colors;

                        for (int i = 1;
                             i <= nodos.Count;
                             i++)
                            {
                            RegistrarColor(
                                nodos[i].Color,
                                true
                            );
                            }

                        // Color final del degradado.
                        RegistrarColor(
                            relleno.Fountain.EndColor,
                            true
                        );

                        break;

                    case VGCore.cdrFillType.cdrNoFill:

                        objetosIgnorados++;
                        break;

                    default:

                        // Patrones, texturas y rellenos no compatibles.
                        objetosIgnorados++;
                        break;
                    }
                }
            catch
                {
                objetosIgnorados++;
                }
            }
        private string ObtenerFirmaColor(VGCore.Color colorOriginal)
            {
            if (colorOriginal == null)
                return "SIN_COLOR";

            try
                {
                VGCore.Color copia =
                    corelApp.CreateColor();

                copia.CopyAssign(colorOriginal);
                copia.ConvertToCMYK();

                return
                    $"C{copia.CMYKCyan}_" +
                    $"M{copia.CMYKMagenta}_" +
                    $"Y{copia.CMYKYellow}_" +
                    $"K{copia.CMYKBlack}";
                }
            catch
                {
                return "COLOR_NO_COMPATIBLE";
                }
            }
        private void RegistrarGrupoComplejo(VGCore.Shape grupo, string motivo = "Propiedades diferentes")
            {
            gruposComplejosEncontrados++;
            objetosIgnorados++;

            string nombreGrupo = "";

            try
                {
                nombreGrupo = grupo.Name;
                }
            catch
                {
                nombreGrupo = "";
                }

            if (string.IsNullOrWhiteSpace(nombreGrupo))
                {
                nombreGrupo =
                    $"Grupo sin nombre #{gruposComplejosEncontrados}";
                }

            string detalle =
                nombreGrupo +
                Environment.NewLine +
                "Motivo: " +
                motivo;

            if (!nombresGruposComplejos.Contains(detalle))
                {
                nombresGruposComplejos.Add(detalle);
                }
            }
        private void AnalizarTrazo(VGCore.Shape objeto)
            {
            try
                {
                VGCore.Outline trazo = objeto.Outline;

                if (trazo == null)
                    return;

                if (trazo.Type ==
                    VGCore.cdrOutlineType.cdrNoOutline)
                    {
                    return;
                    }

                RegistrarColor(
                    trazo.Color,
                    false,
                    true
                );
                }
            catch
                {
                objetosIgnorados++;
                }
            }
        private void RegistrarColor(VGCore.Color colorOriginal, bool esDegradado, bool esTrazo = false)
            {
            if (colorOriginal == null)
                return;

            try
                {
                // Creamos una copia para que el análisis
                // no modifique el diseño original.
                VGCore.Color copia =
                    corelApp.CreateColor();

                copia.CopyAssign(colorOriginal);
                copia.ConvertToCMYK();

                int c = copia.CMYKCyan;
                int m = copia.CMYKMagenta;
                int y = copia.CMYKYellow;
                int k = copia.CMYKBlack;

                if (!chkModificarBlancoNegro.Checked)
                    {
                    bool esBlanco =
                        c == 0 &&
                        m == 0 &&
                        y == 0 &&
                        k == 0;

                    bool esNegro =
                        c == 0 &&
                        m == 0 &&
                        y == 0 &&
                        k == 100;

                    if (esBlanco || esNegro)
                        {
                        objetosIgnorados++;
                        return;
                        }
                    }

                string clave =
                    $"C{c}_M{m}_Y{y}_K{k}";

                ColorDetectado encontrado;

                if (!coloresDetectados.TryGetValue(
                    clave,
                    out encontrado))
                    {
                    encontrado = new ColorDetectado
                        {
                        C = c,
                        M = m,
                        Y = y,
                        K = k
                        };

                    coloresDetectados.Add(
                        clave,
                        encontrado
                    );
                    }

                encontrado.Apariciones++;
                encontrado.Referencias.Add(colorOriginal);

                if (esTrazo)
                    {
                    encontrado.TieneTrazo = true;
                    }
                else if (esDegradado)
                    {
                    encontrado.TieneDegradado = true;
                    }
                else
                    {
                    encontrado.TieneUniforme = true;
                    }
                }
            catch
                {
                objetosIgnorados++;
                }
            }
        private void MostrarColoresEnTabla()
            {
            dgvColores.Rows.Clear();

            foreach (
                ColorDetectado color
                in coloresDetectados.Values)
                {
                int indiceFila =
                    dgvColores.Rows.Add();

                DataGridViewRow fila =
                    dgvColores.Rows[indiceFila];

                fila.Cells[colMuestra.Name].Value =
                    CrearMuestraColor(color);

                fila.Cells[colCmykOriginal.Name].Value =
                    $"C:{color.C} " +
                    $"M:{color.M} " +
                    $"Y:{color.Y} " +
                    $"K:{color.K}";

                fila.Cells[colCNuevo.Name].Value =
                    color.C;

                fila.Cells[colMNuevo.Name].Value =
                    color.M;

                fila.Cells[colYNuevo.Name].Value =
                    color.Y;

                fila.Cells[colKNuevo.Name].Value =
                    color.K;

                fila.Cells[colApariciones.Name].Value =
                    color.Apariciones;

                fila.Cells[colTipo.Name].Value =
                    color.Tipo;

                fila.Tag = color;
                }

            dgvColores.ClearSelection();
            }
        private void ActualizarContadores()
            {
            lblObjetosCantidad.Text =
                objetosAnalizados.ToString();

            lblColoresCantidad.Text =
                coloresDetectados.Count.ToString();

            lblDegradadosCantidad.Text =
                degradadosEncontrados.ToString();

            lblIgnoradosCantidad.Text =
                objetosIgnorados.ToString();
            }
        private void MostrarAdvertenciaGruposComplejos()
            {
            if (gruposComplejosEncontrados == 0)
                return;

            StringBuilder mensaje = new StringBuilder();

            mensaje.AppendLine(
                $"Se encontraron {gruposComplejosEncontrados} " +
                "grupos con diferentes propiedades."
            );

            mensaje.AppendLine();
            mensaje.AppendLine("Grupos que debe desagrupar:");
            mensaje.AppendLine();

            foreach (string nombre in nombresGruposComplejos)
                {
                mensaje.AppendLine("• " + nombre);
                }

            mensaje.AppendLine();
            mensaje.AppendLine(
                "Estos grupos no fueron incluidos en el análisis."
            );

            mensaje.AppendLine(
                "Desagrúpelos en CorelDRAW y vuelva a analizar."
            );

            MessageBox.Show(this, 
                mensaje.ToString(),
                "Grupos complejos encontrados",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            }
        private System.Drawing.Bitmap CrearMuestraColor(ColorDetectado color)
            {
            const int ancho = 44;
            const int alto = 22;

            System.Drawing.Bitmap imagen =
                new System.Drawing.Bitmap(ancho, alto);

            System.Drawing.Color colorPantalla =
                ConvertirCmykARgb(
                    color.C,
                    color.M,
                    color.Y,
                    color.K
                );

            using (Graphics graphics = Graphics.FromImage(imagen))
            using (SolidBrush brocha = new SolidBrush(colorPantalla))
            using (Pen borde = new Pen(System.Drawing.Color.DimGray))
                {
                graphics.FillRectangle(
                    brocha,
                    1,
                    1,
                    ancho - 2,
                    alto - 2
                );

                graphics.DrawRectangle(
                    borde,
                    0,
                    0,
                    ancho - 1,
                    alto - 1
                );
                }

            return imagen;
            }
        private System.Drawing.Color ConvertirCmykARgb(int c, int m, int y, int k)
            {
            double cyan = c / 100.0;
            double magenta = m / 100.0;
            double amarillo = y / 100.0;
            double negro = k / 100.0;

            int rojo = (int)(
                255 *
                (1 - cyan) *
                (1 - negro)
            );

            int verde = (int)(
                255 *
                (1 - magenta) *
                (1 - negro)
            );

            int azul = (int)(
                255 *
                (1 - amarillo) *
                (1 - negro)
            );

            return System.Drawing.Color.FromArgb(
                LimitarRgb(rojo),
                LimitarRgb(verde),
                LimitarRgb(azul)
            );
            }
        private int LimitarRgb(int valor)
            {
            return Math.Max(
                0,
                Math.Min(255, valor)
            );
            }
        private void LiberarMuestrasAnteriores()
            {
            foreach (
                DataGridViewRow fila
                in dgvColores.Rows)
                {
                System.Drawing.Image imagen =
                    fila.Cells[colMuestra.Name].Value
                    as System.Drawing.Image;

                if (imagen != null)
                    {
                    imagen.Dispose();
                    }
                }
            }
        private void dgvColores_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
            {
            string nombreColumna =
                dgvColores.Columns[e.ColumnIndex].Name;

            bool esColumnaCmyk =
                nombreColumna == colCNuevo.Name ||
                nombreColumna == colMNuevo.Name ||
                nombreColumna == colYNuevo.Name ||
                nombreColumna == colKNuevo.Name;

            if (!esColumnaCmyk)
                return;

            string contenido =
                Convert.ToString(
                    e.FormattedValue
                ).Trim();

            int valor;

            if (!int.TryParse(
                    contenido,
                    out valor) ||
                valor < 0 ||
                valor > 100)
                {
                e.Cancel = true;

                dgvColores
                    .Rows[e.RowIndex]
                    .Cells[e.ColumnIndex]
                    .ErrorText =
                    "Ingrese un número entre 0 y 100.";
                }
            else
                {
                dgvColores
                    .Rows[e.RowIndex]
                    .Cells[e.ColumnIndex]
                    .ErrorText = "";
                }
            }
        private void dgvColores_CellEndEdit(object sender, DataGridViewCellEventArgs e)
            {
            dgvColores
                .Rows[e.RowIndex]
                .Cells[e.ColumnIndex]
                .ErrorText = "";
            }
        private void btnAplicar_Click(object sender, EventArgs e)
            {
            if (dgvColores.Rows.Count == 0)
                {
                MessageBox.Show(this, 
                    "Primero debe analizar una selección.",
                    "Tithor Automation",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );

                return;
                }

            // Finalizar cualquier edición activa.
            dgvColores.EndEdit();

            if (!ValidarTodosLosValoresCmyk())
                return;

            DialogResult confirmacion =
                MessageBox.Show(this, 
                    "¿Desea aplicar los nuevos valores CMYK?\n\n" +
                    "Se modificarán los rellenos, degradados y trazos " +
                    "encontrados durante el análisis.",
                    "Confirmar cambios",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question
                );

            if (confirmacion != DialogResult.Yes)
                return;

            if (vistaPreviaActiva)
                {
                RestaurarVistaPrevia();

                if (vistaPreviaActiva)
                    return;
                }

            btnAplicar.Enabled = false;
            UseWaitCursor = true;
            Cursor = Cursors.WaitCursor;

            VGCore.Application corel = null;
            VGCore.Document documento = null;

            bool grupoDeshacerIniciado = false;
            bool huboCambios = false;
            bool completado = false;
            bool estadoCorelCapturado = false;
            bool eventosOriginales = true;
            bool optimizacionOriginal = false;
            int coloresModificados = 0;
            int erroresColor = 0;
            int transparenciasEliminadas = 0;

            try
                {
                corel = ObtenerCorel();

                if (corel.Documents.Count == 0)
                    {
                    MessageBox.Show(this, 
                        "No hay ningún documento abierto.",
                        "Tithor Automation",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );

                    return;
                    }

                documento = corel.ActiveDocument;

                // Las referencias de color pertenecen al documento analizado.
                // Aplicar en otro documento dejaría el grupo de deshacer en el lugar equivocado.
                if (documentoAnalisisColor == null ||
                    !documento.Equals(documentoAnalisisColor))
                    {
                    MessageBox.Show(this,
                        "El documento activo no es el que se analizó.\n\n" +
                        "Vuelva al documento analizado o analice la selección del documento actual.",
                        "Tithor Automation",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );

                    return;
                    }

                lblEstadoProceso.Text =
                    "Aplicando cambios...";

                prgProceso.Style =
                    ProgressBarStyle.Marquee;

                eventosOriginales = corel.EventsEnabled;
                optimizacionOriginal = corel.Optimization;
                estadoCorelCapturado = true;

                documento.BeginCommandGroup(
                    "Tithor - Pantonear CMYK"
                );

                grupoDeshacerIniciado = true;

                corel.EventsEnabled = false;
                corel.Optimization = true;

                // Actualizar la tabla solo si todo se aplica; ante un fallo se deshace.
                var filasAplicadas = new List<Tuple<DataGridViewRow, ColorDetectado, int[]>>();

                foreach (DataGridViewRow fila
                         in dgvColores.Rows)
                    {
                    if (fila.IsNewRow)
                        continue;

                    ColorDetectado colorDetectado =
                        fila.Tag as ColorDetectado;

                    if (colorDetectado == null)
                        continue;

                    int c = Convert.ToInt32(
                        fila.Cells[colCNuevo.Name].Value
                    );

                    int m = Convert.ToInt32(
                        fila.Cells[colMNuevo.Name].Value
                    );

                    int y = Convert.ToInt32(
                        fila.Cells[colYNuevo.Name].Value
                    );

                    int k = Convert.ToInt32(
                        fila.Cells[colKNuevo.Name].Value
                    );

                    foreach (VGCore.Color referencia
                             in colorDetectado.Referencias)
                        {
                        try
                            {
                            huboCambios = true;
                            referencia.CMYKAssign(
                                c,
                                m,
                                y,
                                k
                            );

                            coloresModificados++;
                            }
                        catch
                            {
                            erroresColor++;
                            }
                        }

                    filasAplicadas.Add(Tuple.Create(fila, colorDetectado, new[] { c, m, y, k }));
                    }

                if (chkEliminarTransparencias.Checked)
                    {
                    foreach (VGCore.Shape objeto
                             in objetosParaCambios)
                        {
                        try
                            {
                            huboCambios = true;
                            objeto.Transparency
                                .ApplyNoTransparency();

                            transparenciasEliminadas++;
                            }
                        catch
                            {
                            // Algunos tipos de objeto no permiten
                            // modificar la transparencia.
                            }
                        }
                    }

                documento.EndCommandGroup();
                grupoDeshacerIniciado = false;

                foreach (var aplicada in filasAplicadas)
                    {
                    int[] v = aplicada.Item3;
                    ActualizarFilaDespuesDeAplicar(aplicada.Item1, aplicada.Item2, v[0], v[1], v[2], v[3]);
                    }

                completado = true;

                lblEstadoProceso.Text =
                    "Cambios aplicados correctamente";
                }
            catch (Exception ex)
                {
                string reversion = string.Empty;

                try
                    {
                    if (grupoDeshacerIniciado)
                        {
                        documento.EndCommandGroup();
                        grupoDeshacerIniciado = false;
                        }

                    if (huboCambios)
                        {
                        documento.Undo();
                        reversion = "\n\nSe deshicieron los cambios de este intento.";
                        }
                    }
                catch (Exception errorReversion)
                    {
                    reversion =
                        "\n\nNo se pudo confirmar la reversión: " + errorReversion.Message +
                        "\nRevise el documento antes de guardar y vuelva a analizar la selección.";
                    // La tabla ya no refleja con certeza el documento.
                    ReiniciarAnalisis();
                    }

                lblEstadoProceso.Text =
                    "Error al aplicar los cambios";

                MessageBox.Show(this, 
                    $"Tipo: {ex.GetType().FullName}\n" +
                    $"Código: 0x{ex.HResult:X8}\n\n" +
                    ex.Message + reversion,
                    "Error al aplicar",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
                }
            finally
                {
                if (grupoDeshacerIniciado &&
                    documento != null)
                    {
                    try
                        {
                        documento.EndCommandGroup();
                        }
                    catch
                        {
                        }
                    }

                if (estadoCorelCapturado)
                    {
                    // Devolver a Corel el estado que tenía antes de esta operación.
                    try { corel.Optimization = optimizacionOriginal; } catch { }
                    try { corel.EventsEnabled = eventosOriginales; } catch { }
                    }

                if (corel != null)
                    {
                    try
                        {
                        corel.ActiveWindow.Refresh();
                        }
                    catch
                        {
                        }
                    }

                prgProceso.Style =
                    ProgressBarStyle.Blocks;

                prgProceso.Value = 0;

                UseWaitCursor = false;
                Cursor = Cursors.Default;
                btnAplicar.Enabled = dgvColores.Rows.Count > 0;

                Activate();
                BringToFront();
                }

            if (!completado)
                return;

            MessageBox.Show(this, 
                "Proceso terminado.\n\n" +
                $"Colores modificados: {coloresModificados}\n" +
                $"Transparencias procesadas: {transparenciasEliminadas}\n" +
                $"Cambios no aplicados: {erroresColor}\n\n" +
                "Puede deshacer todo desde CorelDRAW con Ctrl + Z.",
                "Tithor Automation",
                MessageBoxButtons.OK,
                erroresColor == 0
                    ? MessageBoxIcon.Information
                    : MessageBoxIcon.Warning
            );
            }
        private bool ValidarTodosLosValoresCmyk()
            {
            foreach (DataGridViewRow fila
                     in dgvColores.Rows)
                {
                if (fila.IsNewRow)
                    continue;

                string[] columnas =
                {
            colCNuevo.Name,
            colMNuevo.Name,
            colYNuevo.Name,
            colKNuevo.Name
        };

                foreach (string nombreColumna
                         in columnas)
                    {
                    object contenido =
                        fila.Cells[nombreColumna].Value;

                    int valor;

                    if (!int.TryParse(
                            Convert.ToString(contenido),
                            out valor) ||
                        valor < 0 ||
                        valor > 100)
                        {
                        dgvColores.CurrentCell =
                            fila.Cells[nombreColumna];

                        MessageBox.Show(this, 
                            "Todos los valores CMYK deben ser " +
                            "números entre 0 y 100.",
                            "Valor CMYK incorrecto",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning
                        );

                        return false;
                        }
                    }
                }

            return true;
            }
        private void ActualizarFilaDespuesDeAplicar(DataGridViewRow fila, ColorDetectado color, int c, int m, int y, int k)
            {
            System.Drawing.Image imagenAnterior =
                fila.Cells[colMuestra.Name].Value
                as System.Drawing.Image;

            color.C = c;
            color.M = m;
            color.Y = y;
            color.K = k;

            fila.Cells[colCmykOriginal.Name].Value =
                $"C:{c} M:{m} Y:{y} K:{k}";

            fila.Cells[colMuestra.Name].Value =
                CrearMuestraColor(color);

            imagenAnterior?.Dispose();
            }
        private sealed class ColorResaltadoOriginal
            {
            public VGCore.Color Referencia;
            public VGCore.Color Original;
            }
        private readonly List<ColorResaltadoOriginal> originalesResaltado = new List<ColorResaltadoOriginal>();
        private ColorDetectado colorResaltadoActual;
        private VGCore.Document documentoAnalisisColor;
        private VGCore.Application corelResaltado;
        private bool cambiandoResaltado;

        private void dgvColores_SelectionChanged(object sender, EventArgs e)
            {
            if (!vistaPreviaActiva || cambiandoResaltado)
                return;
            ColorDetectado seleccionado = dgvColores.CurrentRow == null ? null : dgvColores.CurrentRow.Tag as ColorDetectado;
            if (seleccionado == colorResaltadoActual)
                return;
            RestaurarVistaPrevia();
            if (!vistaPreviaActiva && seleccionado != null)
                ResaltarColorSeleccionado();
            }

        private void CorelAntesDeGuardarResaltado(VGCore.Document documento, bool guardarComo, string ruta)
            {
            if (vistaPreviaActiva && EscaladorPowerClip.MismoDocumento(documento, documentoVistaPrevia))
                RestaurarVistaPrevia();
            }

        private void CorelConsultarGuardarResaltado(VGCore.Document documento, ref bool cancelar)
            {
            if (!vistaPreviaActiva || !EscaladorPowerClip.MismoDocumento(documento, documentoVistaPrevia))
                return;
            RestaurarVistaPrevia();
            // No anular una cancelación solicitada por otro controlador.
            cancelar = cancelar || vistaPreviaActiva;
            }

        private void frmPrincipal_DesactivarResaltado(object sender, EventArgs e)
            {
            // Al devolver el foco a Corel se restauran los colores antes de editar o guardar.
            if (vistaPreviaActiva && !cambiandoResaltado)
                RestaurarVistaPrevia();
            }

        private VGCore.Color CrearColorResaltado(ColorDetectado color, VGCore.Application corel)
            {
            // Complementario RGB aproximado a partir del CMYK analizado.
            int r = (int)Math.Round(255 * (1 - color.C / 100.0) * (1 - color.K / 100.0));
            int g = (int)Math.Round(255 * (1 - color.M / 100.0) * (1 - color.K / 100.0));
            int b = (int)Math.Round(255 * (1 - color.Y / 100.0) * (1 - color.K / 100.0));
            int rr = 255 - r, gg = 255 - g, bb = 255 - b;
            if (Math.Abs(rr - r) + Math.Abs(gg - g) + Math.Abs(bb - b) < 180)
                {
                rr = 255;
                gg = 0;
                bb = 255;
                }
            VGCore.Color contraste = corel.CreateColor();
            contraste.RGBAssign(rr, gg, bb);
            return contraste;
            }

        private void LimpiarResaltadoDesconectado()
            {
            // Las referencias COM de un documento cerrado no se pueden restaurar.
            VGCore.Application anterior = corelResaltado;
            corelResaltado = null;
            vistaPreviaActiva = false;
            originalesResaltado.Clear();
            documentoVistaPrevia = null;
            documentoAnalisisColor = null;
            colorResaltadoActual = null;
            if (anterior != null)
                {
                try { anterior.DocumentBeforeSave -= CorelAntesDeGuardarResaltado; } catch { }
                try { anterior.QueryDocumentSave -= CorelConsultarGuardarResaltado; } catch { }
                }
            if (IsDisposed || Disposing) return;
            btnVistaPrevia.Text = "Resaltar color";
            btnVistaPrevia.Enabled = false;
            btnAplicar.Enabled = false;
            lblEstadoProceso.Text = "Documento cerrado o CorelDRAW desconectado. Vuelva a analizar.";
            }

        private bool DocumentoResaltadoSigueAbierto()
            {
            if (corelResaltado == null || documentoVistaPrevia == null) return false;
            // No basta con conservar el objeto COM: el documento debe seguir en la aplicación.
            for (int i = 1; i <= corelResaltado.Documents.Count; i++)
                if (EscaladorPowerClip.MismoDocumento(corelResaltado.Documents[i], documentoVistaPrevia))
                    return true;
            return false;
            }

        private void RestaurarVistaPrevia()
            {
            if (!vistaPreviaActiva || cambiandoResaltado)
                return;
            try
                {
                if (!DocumentoResaltadoSigueAbierto())
                    {
                    LimpiarResaltadoDesconectado();
                    return;
                    }
                }
            catch (System.Runtime.InteropServices.COMException)
                {
                LimpiarResaltadoDesconectado();
                return;
                }
            catch (System.Runtime.InteropServices.InvalidComObjectException)
                {
                LimpiarResaltadoDesconectado();
                return;
                }
            cambiandoResaltado = true;
            bool temporizadorActivo = tmrConexionCorel.Enabled;
            tmrConexionCorel.Stop();
            try
                {
                // Se conservan las copias que fallen para poder reintentar la restauración.
                for (int i = originalesResaltado.Count - 1; i >= 0; i--)
                    {
                    try
                        {
                        originalesResaltado[i].Referencia.CopyAssign(originalesResaltado[i].Original);
                        originalesResaltado.RemoveAt(i);
                        }
                    catch (Exception ex)
                        {
                        Debug.WriteLine("Restaurar color: " + ex.Message);
                        }
                    }
                vistaPreviaActiva = originalesResaltado.Count > 0;
                if (!vistaPreviaActiva)
                    {
                    if (corelResaltado != null)
                        {
                        try { corelResaltado.DocumentBeforeSave -= CorelAntesDeGuardarResaltado; } catch { }
                        try { corelResaltado.QueryDocumentSave -= CorelConsultarGuardarResaltado; } catch { }
                        }
                    corelResaltado = null;
                    documentoVistaPrevia = null;
                    colorResaltadoActual = null;
                    btnVistaPrevia.Text = "Resaltar color";
                    lblEstadoProceso.Text = "Color original restaurado";
                    }
                else
                    {
                    btnVistaPrevia.Text = "Restaurar color";
                    lblEstadoProceso.Text = "No se restauraron todos los colores. Mantenga abierto el documento y pulse Restaurar color.";
                    }
                try { if (corelApp != null) corelApp.ActiveWindow.Refresh(); } catch { }
                }
            finally
                {
                cambiandoResaltado = false;
                if (temporizadorActivo) tmrConexionCorel.Start();
                }
            }

        private void btnVistaPrevia_Click(object sender, EventArgs e)
            {
            if (vistaPreviaActiva)
                RestaurarVistaPrevia();
            else
                ResaltarColorSeleccionado();
            }

        private void ResaltarColorSeleccionado()
            {
            if (cambiandoResaltado || vistaPreviaActiva)
                return;
            ColorDetectado seleccionado = dgvColores.CurrentRow == null ? null : dgvColores.CurrentRow.Tag as ColorDetectado;
            if (seleccionado == null)
                {
                lblEstadoProceso.Text = "Seleccione un color de la tabla para resaltarlo.";
                return;
                }
            cambiandoResaltado = true;
            bool temporizadorActivo = tmrConexionCorel.Enabled;
            tmrConexionCorel.Stop();
            string error = null;
            try
                {
                VGCore.Application corel = ObtenerCorel();
                if (corel.Documents.Count == 0 || documentoAnalisisColor == null || !corel.ActiveDocument.Equals(documentoAnalisisColor))
                    throw new InvalidOperationException("Vuelva al documento analizado o analice la selección del documento actual.");
                if (!corel.EventsEnabled)
                    throw new InvalidOperationException("CorelDRAW tiene los eventos deshabilitados. Termine la operación activa antes de resaltar.");

                corelResaltado = corel;
                // Registrar protecciones antes de modificar cualquier color.
                corel.DocumentBeforeSave += CorelAntesDeGuardarResaltado;
                corel.QueryDocumentSave += CorelConsultarGuardarResaltado;
                VGCore.Color contraste = CrearColorResaltado(seleccionado, corel);
                originalesResaltado.Clear();
                // Capturar TODO antes de pintar: puede haber referencias repetidas.
                foreach (VGCore.Color referencia in seleccionado.Referencias)
                    {
                    VGCore.Color original = corel.CreateColor();
                    original.CopyAssign(referencia);
                    originalesResaltado.Add(new ColorResaltadoOriginal { Referencia = referencia, Original = original });
                    }
                documentoVistaPrevia = documentoAnalisisColor;
                colorResaltadoActual = seleccionado;
                vistaPreviaActiva = originalesResaltado.Count > 0;
                foreach (ColorResaltadoOriginal original in originalesResaltado)
                    original.Referencia.CopyAssign(contraste);
                btnVistaPrevia.Text = "Restaurar color";
                lblEstadoProceso.Text = "Color resaltado. Se restaura al volver a CorelDRAW.";
                corel.ActiveWindow.Refresh();
                }
            catch (Exception ex)
                {
                error = ex.Message;
                // También permite restaurar una aplicación parcial.
                vistaPreviaActiva = originalesResaltado.Count > 0;
                }
            finally
                {
                cambiandoResaltado = false;
                if (temporizadorActivo) tmrConexionCorel.Start();
                }
            if (error != null)
                {
                RestaurarVistaPrevia();
                if (corelResaltado != null && !vistaPreviaActiva)
                    {
                    try { corelResaltado.DocumentBeforeSave -= CorelAntesDeGuardarResaltado; } catch { }
                    try { corelResaltado.QueryDocumentSave -= CorelConsultarGuardarResaltado; } catch { }
                    corelResaltado = null;
                    }
                MessageBox.Show(this, "No se pudo resaltar el color.\n\n" + error, "Resaltar color", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        private void lblDegradadosTitulo_Click(object sender, EventArgs e)
            {

            }
        private void lblDegradadosCantidad_Click(object sender, EventArgs e)
            {

            }
        }
    }
