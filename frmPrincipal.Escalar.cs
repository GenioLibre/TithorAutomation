using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using TithorAutomation.Servicios;
using TithorAutomation.Modelos;

namespace TithorAutomation
    {
    public partial class frmPrincipal
        {
        private VGCore.Document documentoEscalar;
        private string firmaEscalar;
        private readonly EscaladorPowerClip escalador = new EscaladorPowerClip();
        private bool modoGuiadoEscalar;
        private List<TareaEscalar> tareasEscalar = new List<TareaEscalar>();
        private List<TareaLoteEscalar> tareasLoteEscalar = new List<TareaLoteEscalar>();

        private sealed class TareaEscalar
            {
            public string Diseno { get; set; }
            public string Corte { get; set; }
            public string DisenoConCorte { get { return Diseno + " - " + Corte; } }
            public string Pieza { get; set; }
            public string Estado { get; set; }
            public List<PiezaEscalable> Destinos { get; set; }

            public TareaEscalar()
                {
                Diseno = string.Empty;
                Corte = "General";
                Pieza = string.Empty;
                Estado = "Pendiente";
                Destinos = new List<PiezaEscalable>();
                }

            public override string ToString()
                {
                return "[" + Estado + "] " + DisenoConCorte + " - " + Pieza + " (" + Destinos.Count + ")";
                }
            }

        private sealed class TareaLoteEscalar
            {
            public string Diseno { get; set; }
            public string Corte { get; set; }
            public string DisenoConCorte { get { return Diseno + " - " + Corte; } }
            public string TipoPedido { get; set; }
            public string Estado { get; set; }
            public List<TareaEscalar> Tareas { get; set; }

            public TareaLoteEscalar()
                {
                Diseno = string.Empty;
                Corte = "General";
                TipoPedido = "camiseta";
                Estado = "Pendiente";
                Tareas = new List<TareaEscalar>();
                }

            public override string ToString()
                {
                return "[" + Estado + "] Seleccionar diseño " + DisenoConCorte + " - " + TipoPedido;
                }
            }

        private void MostrarProgresoOperacion(System.Windows.Forms.ProgressBar barra, int actual, int total)
            {
            barra.Style = total <= 0 ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
            barra.MarqueeAnimationSpeed = total <= 0 ? 30 : 0;
            barra.Value = total <= 0 ? 0 : (int)Math.Max(0, Math.Min(100, (long)actual * 100 / total));
            barra.Refresh();
            }

        private void ConfigurarModuloEscalar()
            {
            if (System.ComponentModel.LicenseManager.UsageMode != System.ComponentModel.LicenseUsageMode.Designtime)
                {
                pnlEscalar.Dock = DockStyle.Fill;
                pnlEscalar.Location = System.Drawing.Point.Empty;
                }

            chkReemplazarContenidoEscalar.Checked = false;
            chkReemplazoPorLote.Checked = false;
            chkReemplazoPorLote.CheckedChanged -= chkReemplazoPorLote_CheckedChanged;
            chkReemplazoPorLote.CheckedChanged += chkReemplazoPorLote_CheckedChanged;

            cboTareaEscalar.SelectedIndexChanged -= cboTareaEscalar_SelectedIndexChanged;
            cboTareaEscalar.SelectedIndexChanged += cboTareaEscalar_SelectedIndexChanged;

            modoGuiadoEscalar = false;
            tareasEscalar.Clear();
            tareasLoteEscalar.Clear();
            ConfigurarColumnasEscalar(true);

            lblEstadoEscalar.Text = "Analiza el documento para comenzar.";
            btnAnalizarEscalar.Enabled = true;
            btnAplicarEscalar.Enabled = false;
            btnAplicarEscalar.Text = "Aplicar diseño";
            btnEscalar.Enabled = true;

            btnEscalar.Click -= btnEscalar_Click;
            btnEscalar.Click += btnEscalar_Click;
            btnAnalizarEscalar.Click -= btnAnalizarEscalar_Click;
            btnAnalizarEscalar.Click += btnAnalizarEscalar_Click;
            btnAplicarEscalar.Click -= btnAplicarEscalar_Click;
            btnAplicarEscalar.Click += btnAplicarEscalar_Click;
            }

        private void btnEscalar_Click(object sender, EventArgs e)
            {
            MostrarPanel(pnlEscalar);
            }

        private VGCore.Document DocumentoActivoEscalar()
            {
            if (vistaPreviaActiva)
                {
                throw new InvalidOperationException("Restaura primero la vista previa de Pantonear.");
                }

            VGCore.Application corel = ObtenerCorel();

            if (corel.Documents.Count == 0)
                {
                throw new InvalidOperationException("Abre el documento con los moldes copiados en CorelDRAW.");
                }

            return corel.ActiveDocument;
            }

        // Actualiza el último análisis con lo que se acaba de aplicar, identificando cada molde por su clave.
        private static void MarcarAplicados(List<PiezaEscalable> piezas, IEnumerable<PiezaEscalable> aplicados)
            {
            var claves = new HashSet<string>(aplicados.Select(x => x.Clave), StringComparer.Ordinal);
            foreach (PiezaEscalable pieza in piezas)
                if (claves.Contains(pieza.Clave))
                    pieza.TieneContenido = true;
            }

        private static string FirmaEscalar(IEnumerable<PiezaEscalable> piezas)
            {
            return string.Join("|", piezas
                .Select(x =>
                    (x.Diseno ?? "") + ":" +
                    (x.Corte ?? "General") + ":" +
                    (x.NombreGrupo ?? "") + ":" +
                    x.Clave + ":" +
                    x.Pieza + ":" +
                    x.Talla + ":" +
                    x.Estado + ":" +
                    x.TieneContenido + ":" +
                    // Leído al analizar: no vuelve a preguntar a CorelDRAW.
                    (x.HuellaContenedor ?? ""))
                .OrderBy(x => x));
            }

        private void MostrarAnalisisEscalar(List<PiezaEscalable> piezas)
            {
            dgvEscalar.Rows.Clear();

            if (modoGuiadoEscalar)
                {
                MostrarColaEscalar(piezas);
                firmaEscalar = FirmaEscalar(piezas);
                return;
                }

            foreach (var grupo in piezas
                .GroupBy(x => new { x.Pieza, x.Talla, x.Estado })
                .OrderBy(x => x.Key.Pieza)
                .ThenBy(x => x.Key.Talla))
                {
                dgvEscalar.Rows.Add(grupo.Key.Pieza, grupo.Key.Talla, grupo.Count(), grupo.Count(x => x.TieneContenido), grupo.Key.Estado);
                }

            lblEstadoEscalar.Text = piezas.Count == 0
                ? "No se encontraron piezas en TITHOR_PRODUCCION."
                : piezas.Count + " piezas detectadas en " + documentoEscalar.Name;

            firmaEscalar = FirmaEscalar(piezas);
            btnAplicarEscalar.Enabled = piezas.Any(x => string.Equals(x.Estado, "Listo", StringComparison.OrdinalIgnoreCase));
            }


        private void ConfigurarColumnasEscalar(bool guiado)
            {
            dgvEscalar.Columns.Clear();
            dgvEscalar.AutoGenerateColumns = false;
            dgvEscalar.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

            if (guiado)
                {
                AgregarColumnaEscalar("colEstadoTareaEscalar", "Estado", 75F, 90);
                AgregarColumnaEscalar("colDisenoTareaEscalar", "Diseño", 120F, 120);
                AgregarColumnaEscalar("colCorteTareaEscalar", "Corte", 80F, 85);
                AgregarColumnaEscalar("colPiezaTareaEscalar", "Pieza", 120F, 120);
                AgregarColumnaEscalar("colDestinosTareaEscalar", "Destinos", 65F, 75);
                }
            else
                {
                AgregarColumnaEscalar("colPiezaEscalarManual", "Pieza", 110F, 110);
                AgregarColumnaEscalar("colTallaEscalarManual", "Talla", 60F, 60);
                AgregarColumnaEscalar("colCantidadEscalarManual", "Cantidad", 70F, 70);
                AgregarColumnaEscalar("colContenidoEscalarManual", "Con contenido", 85F, 100);
                AgregarColumnaEscalar("colEstadoEscalarManual", "Estado", 100F, 100);
                }

            cboTareaEscalar.Visible = true;
            lblPiezaEscalar.Visible = true;
            lblPiezaEscalar.Text = "Tarea:";
            btnAplicarEscalar.Text = "Aplicar diseño";
            }

        private void AgregarColumnaEscalar(string nombre, string titulo, float proporcion, int anchoMinimo)
            {
            DataGridViewTextBoxColumn columna = new DataGridViewTextBoxColumn();
            columna.Name = nombre;
            columna.HeaderText = titulo;
            columna.ReadOnly = true;
            columna.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            columna.FillWeight = proporcion;
            columna.MinimumWidth = anchoMinimo;
            columna.SortMode = DataGridViewColumnSortMode.NotSortable;
            dgvEscalar.Columns.Add(columna);
            }

        private void MostrarColaEscalar(List<PiezaEscalable> piezas)
            {
            tareasEscalar = piezas
                .GroupBy(x => new { Diseno = x.Diseno ?? string.Empty, Corte = x.Corte ?? "General", x.Pieza })
                .Select(grupo => new TareaEscalar
                    {
                    Diseno = grupo.Key.Diseno,
                    Corte = grupo.Key.Corte,
                    Pieza = grupo.Key.Pieza,
                    Destinos = grupo.ToList(),
                    Estado = EstadoTareaEscalar(grupo.ToList())
                    })
                .ToList();

            tareasLoteEscalar = tareasEscalar
                .GroupBy(x => new { Diseno = x.Diseno ?? string.Empty, x.Corte })
                .Select(grupo => CrearTareaLoteEscalar(grupo.Key.Diseno, grupo.Key.Corte, grupo.ToList()))
                .ToList();

            foreach (TareaEscalar tarea in tareasEscalar)
                {
                int indice = dgvEscalar.Rows.Add(tarea.Estado, tarea.Diseno, tarea.Corte, tarea.Pieza, tarea.Destinos.Count);
                DataGridViewRow fila = dgvEscalar.Rows[indice];
                fila.Tag = tarea;

                if (tarea.Estado == "Completado")
                    fila.Cells[0].Style.ForeColor = System.Drawing.Color.FromArgb(30, 150, 70);
                else if (tarea.Estado == "Con error")
                    {
                    fila.DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(255, 235, 235);
                    fila.Cells[0].Style.ForeColor = System.Drawing.Color.FromArgb(200, 45, 45);
                    }
                }

            ConfigurarComboTareasEscalar();
            ActualizarEstadoSeleccionEscalar(piezas.Count);
            }

        private TareaLoteEscalar CrearTareaLoteEscalar(string diseno, string corte, List<TareaEscalar> tareas)
            {
            bool incluyeShort = tareas.Any(x => AnalizadorMasterCorel.NormalizarCodigo(x.Pieza).Contains("short"));
            bool esFunda = planProduccionActual != null &&
                (planProduccionActual.CodigoProducto ?? string.Empty).IndexOf("FUNDA", StringComparison.OrdinalIgnoreCase) >= 0;
            TareaLoteEscalar lote = new TareaLoteEscalar();
            lote.Diseno = string.IsNullOrWhiteSpace(diseno) ? "sin nombre" : diseno;
            bool incluyeCamiseta = planProduccionActual != null && planProduccionActual.Moldes.Any(m =>
                string.Equals(m.Pieza, "Camiseta", StringComparison.OrdinalIgnoreCase) &&
                tareas.Any(t => t.Destinos.Any(d => d.NombreGrupo == m.NombreDestino)));
            lote.TipoPedido = esFunda ? "funda" : (incluyeShort ? (incluyeCamiseta ? "camiseta y short" : "short") : "camiseta");
            lote.Corte = corte;
            lote.Tareas = tareas;

            if (tareas.Any(x => x.Estado == "Con error"))
                lote.Estado = "Con error";
            else if (tareas.All(x => x.Estado == "Completado"))
                lote.Estado = "Completado";
            else if (tareas.Any(x => x.Estado == "Completado" || x.Estado == "Parcial"))
                lote.Estado = "Parcial";
            else
                lote.Estado = "Pendiente";

            return lote;
            }

        private void ConfigurarComboTareasEscalar()
            {
            cboTareaEscalar.DataSource = null;
            cboTareaEscalar.Enabled = !chkReemplazoPorLote.Checked;

            if (chkReemplazoPorLote.Checked)
                {
                cboTareaEscalar.DataSource = tareasLoteEscalar;
                TareaLoteEscalar pendiente = tareasLoteEscalar.FirstOrDefault(x => x.Estado == "Pendiente" || x.Estado == "Parcial");
                if (pendiente != null) cboTareaEscalar.SelectedItem = pendiente;
                else if (tareasLoteEscalar.Count > 0) cboTareaEscalar.SelectedIndex = 0;
                btnAplicarEscalar.Text = "Aplicar todos";
                }
            else
                {
                cboTareaEscalar.DataSource = tareasEscalar;
                TareaEscalar pendiente = tareasEscalar.FirstOrDefault(x => x.Estado == "Pendiente" || x.Estado == "Parcial");
                if (pendiente != null) cboTareaEscalar.SelectedItem = pendiente;
                else if (tareasEscalar.Count > 0) cboTareaEscalar.SelectedIndex = 0;
                btnAplicarEscalar.Text = "Aplicar diseño";
                }
            }

        private void ActualizarEstadoSeleccionEscalar(int cantidadPiezas)
            {
            if (cantidadPiezas == 0)
                {
                lblEstadoEscalar.Text = "No se encontraron destinos del pedido. Vuelva a copiar los moldes.";
                btnAplicarEscalar.Enabled = false;
                return;
                }

            if (chkReemplazoPorLote.Checked)
                {
                lblEstadoEscalar.Text = "Se validarán y aplicarán todos los diseños del pedido usando sus capas en CorelDRAW.";
                btnAplicarEscalar.Enabled = tareasEscalar.Count > 0;
                return;
                }

            TareaEscalar actual = ObtenerTareaEscalarActual();
            bool pendientes = tareasEscalar.Any(x => x.Estado == "Pendiente" || x.Estado == "Parcial");
            if (!pendientes && tareasEscalar.Any(x => x.Estado == "Con error"))
                lblEstadoEscalar.Text = "Hay destinos con error. Revise los nombres y vuelva a copiar los moldes.";
            else if (!pendientes)
                lblEstadoEscalar.Text = "Escalado completado. Puede elegir una tarea para corregirla.";
            else if (actual != null)
                lblEstadoEscalar.Text = "Seleccione en CorelDRAW: " + actual.DisenoConCorte + " - " + actual.Pieza + ".";
            btnAplicarEscalar.Enabled = actual != null && actual.Estado != "Con error";
            }

        private string EstadoTareaEscalar(List<PiezaEscalable> destinos)
            {
            if (destinos.Any(x => !string.Equals(x.Estado, "Listo", StringComparison.OrdinalIgnoreCase)))
                return "Con error";

            if (destinos.All(x => x.TieneContenido))
                return "Completado";

            if (destinos.Any(x => x.TieneContenido))
                return "Parcial";

            return "Pendiente";
            }

        private TareaEscalar ObtenerTareaEscalarActual()
            {
            if (cboTareaEscalar != null && cboTareaEscalar.SelectedItem is TareaEscalar)
                return (TareaEscalar)cboTareaEscalar.SelectedItem;

            return tareasEscalar.FirstOrDefault(x => x.Estado == "Pendiente" || x.Estado == "Parcial");
            }

        private TareaLoteEscalar ObtenerTareaLoteEscalarActual()
            {
            if (cboTareaEscalar != null && cboTareaEscalar.SelectedItem is TareaLoteEscalar)
                return (TareaLoteEscalar)cboTareaEscalar.SelectedItem;

            return tareasLoteEscalar.FirstOrDefault(x => x.Estado == "Pendiente" || x.Estado == "Parcial");
            }

        private void chkReemplazoPorLote_CheckedChanged(object sender, EventArgs e)
            {
            if (!modoGuiadoEscalar) return;
            ConfigurarComboTareasEscalar();
            ActualizarEstadoSeleccionEscalar(tareasEscalar.SelectMany(x => x.Destinos).Count());
            }

        private void cboTareaEscalar_SelectedIndexChanged(object sender, EventArgs e)
            {
            if (!modoGuiadoEscalar) return;

            if (chkReemplazoPorLote.Checked)
                {
                lblEstadoEscalar.Text = "Se validarán y aplicarán todos los diseños del pedido usando sus capas en CorelDRAW.";
                btnAplicarEscalar.Enabled = tareasEscalar.Count > 0;
                return;
                }

            TareaEscalar tarea = ObtenerTareaEscalarActual();

            if (tarea == null)
                {
                btnAplicarEscalar.Enabled = false;
                return;
                }

            lblEstadoEscalar.Text = tarea.Estado == "Completado"
                ? "Tarea completada. Active Reemplazar contenido para corregir: " + tarea.DisenoConCorte + " - " + tarea.Pieza + "."
                : "Seleccione en CorelDRAW: " + tarea.DisenoConCorte + " - " + tarea.Pieza + ".";
            btnAplicarEscalar.Enabled = tarea.Estado != "Con error";
            }

        private void BuscarReferenciasLote(VGCore.Shape objeto, Dictionary<string, List<VGCore.Shape>> referencias)
            {
            if (objeto == null) return;

            string codigo = AnalizadorMasterCorel.NormalizarCodigo(objeto.Name ?? string.Empty);
            if (codigo.StartsWith("diseno_"))
                {
                string pieza = NormalizarReferenciaLote(codigo.Substring("diseno_".Length));
                if (!referencias.ContainsKey(pieza)) referencias[pieza] = new List<VGCore.Shape>();
                referencias[pieza].Add(objeto);
                }

            if (objeto.Type == VGCore.cdrShapeType.cdrGroupShape && objeto.PowerClip == null)
                {
                for (int i = 1; i <= objeto.Shapes.Count; i++)
                    BuscarReferenciasLote(objeto.Shapes[i], referencias);
                }
            }

        private string NormalizarReferenciaLote(string codigo)
            {
            string valor = AnalizadorMasterCorel.NormalizarCodigo(codigo ?? string.Empty);

            if (valor.StartsWith("funda_"))
                {
                valor = valor.Substring("funda_".Length);
                string[] partes = valor.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);

                if (partes.Length > 1 && (partes[0] == "s" || partes[0] == "m" || partes[0] == "l"))
                    valor = string.Join("_", partes.Skip(1));
                }

            if (valor == "lado_izquierdo") valor = "lateral_izquierdo";
            if (valor == "lado_derecho") valor = "lateral_derecho";
            return valor;
            }

        private string CodigoReferenciaLote(string pieza)
            {
            return NormalizarReferenciaLote(pieza);
            }

        private void AplicarLoteGuiado()
            {
            int tareasProcesadas = 0;
            int destinosProcesados = 0;
            List<PiezaEscalable> piezas = null;
            var aplicados = new List<PiezaEscalable>();

            try
                {
                if (documentoEscalar == null || planProduccionActual == null)
                    throw new InvalidOperationException("Analice primero el pedido desde Escalar.");

                VGCore.Document documento = DocumentoActivoEscalar();
                if (!EscaladorPowerClip.MismoDocumento(documento, documentoEscalar))
                    throw new InvalidOperationException("El documento activo cambió. Vuelva a analizarlo.");

                escalador.LimpiarCacheDisenos();
                piezas = escalador.AnalizarPedido(documento, planProduccionActual);
                if (FirmaEscalar(piezas) != firmaEscalar)
                    {
                    MostrarAnalisisEscalar(piezas);
                    throw new InvalidOperationException("Los moldes cambiaron. Se actualizó la cola; revise y vuelva a aplicar.");
                    }

                bool reemplazar = chkReemplazarContenidoEscalar.Checked;
                List<TareaEscalar> tareasAplicar = tareasEscalar
                    .Where(x => reemplazar || x.Estado != "Completado").ToList();
                if (tareasAplicar.Count == 0)
                    throw new InvalidOperationException("El pedido ya está completado. Active Reemplazar contenido para volver a aplicar todos los diseños.");

                // Validar el pedido completo antes de duplicar o reemplazar un solo objeto.
                var capas = new Dictionary<string, List<VGCore.Layer>>(StringComparer.OrdinalIgnoreCase);
                for (int p = 1; p <= documento.Pages.Count; p++)
                    for (int l = 1; l <= documento.Pages[p].Layers.Count; l++)
                        {
                        VGCore.Layer capa = documento.Pages[p].Layers[l];
                        string clave = AnalizadorMasterCorel.NormalizarCodigo(capa.Name);
                        if (clave == "tithor_produccion") continue;
                        if (!capas.ContainsKey(clave)) capas[clave] = new List<VGCore.Layer>();
                        capas[clave].Add(capa);
                        }

                var referenciasPorTarea = new Dictionary<TareaEscalar, VGCore.Shape>();
                var errores = new List<string>();
                foreach (var diseno in tareasEscalar.GroupBy(x => AnalizadorMasterCorel.NormalizarCodigo(x.Diseno)))
                    {
                    string nombre = diseno.First().Diseno;
                    if (string.IsNullOrWhiteSpace(diseno.Key))
                        { errores.Add("Hay filas del pedido sin Diseño."); continue; }
                    if (!capas.ContainsKey(diseno.Key))
                        { errores.Add("Falta la capa del diseño: " + nombre + "."); continue; }
                    if (capas[diseno.Key].Count != 1)
                        { errores.Add("La capa del diseño " + nombre + " está duplicada en el documento."); continue; }

                    VGCore.Layer capa = capas[diseno.Key][0];
                    lblEstadoEscalar.Text = "Validando diseño " + nombre + "...";
                    lblEstadoEscalar.Refresh();
                    var referencias = new Dictionary<string, List<VGCore.Shape>>(StringComparer.OrdinalIgnoreCase);
                    // Cada hijo directo es una pieza; no buscar dentro de su contenido.
                    for (int i = 1; i <= capa.Shapes.Count; i++)
                        {
                        VGCore.Shape referencia = capa.Shapes[i];
                        if (referencia.Type == VGCore.cdrShapeType.cdrTextShape) continue;
                        string codigo = AnalizadorMasterCorel.NormalizarCodigo(referencia.Name);
                        if (codigo.StartsWith("diseno_")) codigo = codigo.Substring("diseno_".Length);
                        codigo = NormalizarReferenciaLote(codigo);
                        if (string.IsNullOrWhiteSpace(codigo)) continue;
                        if (!referencias.ContainsKey(codigo)) referencias[codigo] = new List<VGCore.Shape>();
                        referencias[codigo].Add(referencia);
                        }

                    foreach (TareaEscalar tarea in diseno)
                        {
                        string codigo = CodigoReferenciaLote(tarea.Pieza);
                        string contexto = nombre + " / " + tarea.Corte + " / " + tarea.Pieza;
                        if (!referencias.ContainsKey(codigo))
                            { errores.Add(contexto + ": falta la pieza."); continue; }
                        if (referencias[codigo].Count != 1)
                            { errores.Add(contexto + ": la pieza está duplicada."); continue; }
                        VGCore.Shape referencia = referencias[codigo][0];
                        if (referencia.PowerClip == null || referencia.PowerClip.Shapes.Count == 0)
                            { errores.Add(contexto + ": la referencia debe ser un PowerClip con contenido."); continue; }
                        referenciasPorTarea[tarea] = referencia;
                        if (tarea.Estado == "Con error")
                            errores.Add(contexto + ": " + string.Join(", ", tarea.Destinos.Where(x => x.Estado != "Listo").Select(x => x.Estado).Distinct()));
                        if (!tareasAplicar.Contains(tarea)) continue;
                        var destinos = tarea.Destinos.Where(x => reemplazar || !x.TieneContenido).ToList();
                        try { escalador.Validar(referencia, destinos, reemplazar, false); } // diseño y moldes en capas distintas
                        catch (Exception ex) { errores.Add(contexto + ": " + ex.Message); }
                        }
                    }

                lblEstadoEscalar.Text = "Validación terminada.";
                lblEstadoEscalar.Refresh();
                if (errores.Count > 0)
                    throw new InvalidOperationException("No se modificó ningún molde. Revise el pedido:\n\n• " + string.Join("\n• ", errores.Distinct()));

                int totalLote = tareasAplicar.Sum(x => x.Destinos.Count(y => reemplazar || !y.TieneContenido));
                MostrarProgresoOperacion(prgEscalar, 0, totalLote);
                btnAnalizarEscalar.Enabled = false;
                btnAplicarEscalar.Enabled = false;
                chkReemplazoPorLote.Enabled = false;
                UseWaitCursor = true;
                Cursor = Cursors.WaitCursor;
                bool temporizadorActivo = tmrConexionCorel.Enabled;
                tmrConexionCorel.Stop();

                try
                    {
                    foreach (TareaEscalar tarea in tareasAplicar)
                        {
                        List<PiezaEscalable> destinos = chkReemplazarContenidoEscalar.Checked
                            ? tarea.Destinos
                            : tarea.Destinos.Where(x => !x.TieneContenido).ToList();

                        lblEstadoEscalar.Text = "Aplicando lote " + tarea.DisenoConCorte + ": " + tarea.Pieza + "...";
                        lblEstadoEscalar.Refresh();

                        destinosProcesados += escalador.Aplicar(
                            documento,
                            referenciasPorTarea[tarea],
                            destinos,
                            chkReemplazarContenidoEscalar.Checked,
                            delegate (int actual, int cantidad)
                                {
                                MostrarProgresoOperacion(prgEscalar, destinosProcesados + actual, totalLote);
                                lblEstadoEscalar.Text = "Aplicando " + tarea.DisenoConCorte + " - " + tarea.Pieza + ": " + actual + " de " + cantidad + "...";
                                lblEstadoEscalar.Refresh();
                                },
                            ObtenerCorel(),
                            false); // ya validado arriba para todo el lote

                        aplicados.AddRange(destinos);
                        tareasProcesadas++;
                        }
                    }
                finally
                    {
                    if (temporizadorActivo) tmrConexionCorel.Start();
                    }

                // Sin reescanear el documento: marcar como aplicados los destinos procesados.
                MarcarAplicados(piezas, aplicados);
                MostrarAnalisisEscalar(piezas);
                MostrarProgresoOperacion(prgEscalar, 1, 1);
                lblEstadoEscalar.Text = "Pedido completado. Se procesaron " + destinosProcesados + " destinos.";

                if (!IsDisposed) { Activate(); BringToFront(); }
                MessageBox.Show(IsDisposed ? null : this,
                    "Terminó de aplicar todos los diseños por capas.\n\nDiseños: " + tareasAplicar.Select(x => AnalizadorMasterCorel.NormalizarCodigo(x.Diseno)).Distinct().Count() +
                    "\nPartes procesadas: " + tareasProcesadas +
                    "\nDestinos procesados: " + destinosProcesados +
                    "\n\nLos campos Nombre y Numero se reemplazaron con los datos del Excel.",
                    "Lote aplicado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            catch (Exception ex)
                {
                if (!IsDisposed)
                    {
                    // Las partes terminadas antes del error ya están en Corel: mostrarlas como hechas.
                    if (piezas != null && aplicados.Count > 0)
                        {
                        try
                            {
                            MarcarAplicados(piezas, aplicados);
                            MostrarAnalisisEscalar(piezas);
                            }
                        catch
                            {
                            }
                        }

                    MostrarProgresoOperacion(prgEscalar, 0, 1);
                    lblEstadoEscalar.Text = tareasProcesadas > 0
                        ? "Lote pausado después de " + tareasProcesadas + " partes. Corrija el error y continúe."
                        : "Lote detenido. Corrija las referencias y vuelva a aplicar.";
                    }
                // Si Corel se cae, la ventana puede quedar cerrada antes de avisar.
                MessageBox.Show(IsDisposed ? null : this, ex.Message, "Escalar por lote", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            finally
                {
                if (!IsDisposed)
                    {
                    UseWaitCursor = false;
                    Cursor = Cursors.Default;
                    btnAnalizarEscalar.Enabled = true;
                    chkReemplazoPorLote.Enabled = true;
                    btnAplicarEscalar.Enabled = tareasEscalar.Count > 0;
                    }
                }
            }

        private void AplicarTareaGuiada()
            {
            try
                {
                if (documentoEscalar == null || planProduccionActual == null)
                    throw new InvalidOperationException("Analice primero el pedido desde Escalar.");

                VGCore.Document documento = DocumentoActivoEscalar();

                if (!EscaladorPowerClip.MismoDocumento(documento, documentoEscalar))
                    throw new InvalidOperationException("El documento activo cambió. Vuelva a analizarlo.");

                escalador.LimpiarCacheDisenos();
                List<PiezaEscalable> piezas = escalador.AnalizarPedido(documento, planProduccionActual);

                if (FirmaEscalar(piezas) != firmaEscalar)
                    {
                    MostrarAnalisisEscalar(piezas);
                    throw new InvalidOperationException("Los moldes cambiaron. Se actualizó la cola; revise y vuelva a aplicar.");
                    }

                TareaEscalar tarea = ObtenerTareaEscalarActual();

                if (tarea == null)
                    throw new InvalidOperationException("No quedan tareas pendientes.");

                VGCore.ShapeRange seleccion = documento.SelectionRange;

                bool seleccionValida = seleccion.Count == 1 &&
                    (seleccion[1].Type == VGCore.cdrShapeType.cdrGroupShape ||
                     (seleccion[1].PowerClip != null && seleccion[1].PowerClip.Shapes.Count > 0));

                if (!seleccionValida)
                    throw new InvalidOperationException("Seleccione un único grupo o PowerClip plantilla para " + tarea.DisenoConCorte + " - " + tarea.Pieza + ".");

                List<PiezaEscalable> destinos = chkReemplazarContenidoEscalar.Checked
                    ? tarea.Destinos
                    : tarea.Destinos.Where(x => !x.TieneContenido).ToList();

                if (destinos.Count == 0)
                    throw new InvalidOperationException("Esta tarea ya está completada. Active Reemplazar contenido para corregirla.");

                btnAnalizarEscalar.Enabled = false;
                btnAplicarEscalar.Enabled = false;
                UseWaitCursor = true;
                Cursor = Cursors.WaitCursor;
                MostrarProgresoOperacion(prgEscalar, 0, destinos.Count);
                lblEstadoEscalar.Text = "Aplicando " + tarea.DisenoConCorte + " - " + tarea.Pieza + "...";

                bool temporizadorActivo = tmrConexionCorel.Enabled;
                tmrConexionCorel.Stop();

                int total;

                try
                    {
                    total = escalador.Aplicar(
                        documento,
                        seleccion[1],
                        destinos,
                        chkReemplazarContenidoEscalar.Checked,
                        delegate (int actual, int cantidad)
                            {
                            MostrarProgresoOperacion(prgEscalar, actual, cantidad);
                            lblEstadoEscalar.Text =
                                "Aplicando " + tarea.DisenoConCorte + " - " + tarea.Pieza +
                                ": " + actual + " de " + cantidad + "...";
                            lblEstadoEscalar.Refresh();
                            },
                        ObtenerCorel());
                    }
                finally
                    {
                    if (temporizadorActivo)
                        tmrConexionCorel.Start();
                    }

                // Sin reescanear el documento: marcar como aplicados los destinos procesados.
                MarcarAplicados(piezas, destinos);
                MostrarAnalisisEscalar(piezas);
                MostrarProgresoOperacion(prgEscalar, 1, 1);

                TareaEscalar siguiente = tareasEscalar.FirstOrDefault(x => x.Estado == "Pendiente" || x.Estado == "Parcial");
                lblEstadoEscalar.Text = siguiente == null
                    ? "Escalado completado. Se aplicaron " + total + " destinos en el último paso. Puede elegir una tarea para corregirla."
                    : "Listo. Ahora seleccione: " + siguiente.DisenoConCorte + " - " + siguiente.Pieza + ".";

                Activate();
                BringToFront();

                MessageBox.Show(
                    this,
                    "Terminó de aplicar el diseño.\n\n" +
                    "Diseño: " + tarea.DisenoConCorte + "\n" +
                    "Pieza: " + tarea.Pieza + "\n" +
                    "Destinos procesados: " + total + "\n\n" +
                    "Los objetos de texto llamados Nombre y Numero se reemplazaron con los datos correspondientes del Excel.",
                    "Diseño aplicado",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                }
            catch (Exception ex)
                {
                MostrarProgresoOperacion(prgEscalar, 0, 1);
                lblEstadoEscalar.Text = "Revise el mensaje y continúe con la tarea pendiente.";
                MessageBox.Show(this, ex.Message, "Escalar pedido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            finally
                {
                UseWaitCursor = false;
                Cursor = Cursors.Default;
                btnAnalizarEscalar.Enabled = true;
                TareaEscalar tareaActual = ObtenerTareaEscalarActual();
                btnAplicarEscalar.Enabled = tareaActual != null && tareaActual.Estado != "Con error";
                }
            }

        private void btnAnalizarEscalar_Click(object sender, EventArgs e)
            {
            try
                {
                btnAnalizarEscalar.Enabled = false;
                btnAplicarEscalar.Enabled = false;
                firmaEscalar = null;
                documentoEscalar = null;
                tareasEscalar.Clear();
                tareasLoteEscalar.Clear();
                dgvEscalar.Rows.Clear();
                MostrarProgresoOperacion(prgEscalar, 0, 0);
                lblEstadoEscalar.Text = "Analizando los moldes...";

                documentoEscalar = DocumentoActivoEscalar();
                if (planProduccionActual == null || planProduccionActual.Moldes == null || planProduccionActual.Moldes.Count == 0)
                    throw new InvalidOperationException("No existe un pedido activo.\n\n" + (motivoSinPlanProduccion ?? "Analice o recupere primero el Excel desde Moldes."));

                modoGuiadoEscalar = true;
                ConfigurarColumnasEscalar(true);

                List<PiezaEscalable> piezas = escalador.AnalizarPedido(documentoEscalar, planProduccionActual);

                MostrarAnalisisEscalar(piezas);
                MostrarProgresoOperacion(prgEscalar, 1, 1);
                }
            catch (Exception ex)
                {
                MostrarProgresoOperacion(prgEscalar, 0, 1);
                firmaEscalar = null;
                documentoEscalar = null;
                btnAplicarEscalar.Enabled = false;
                lblEstadoEscalar.Text = "No se pudo completar el análisis.";

                MessageBox.Show(this, ex.Message, "Analizar moldes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            finally
                {
                btnAnalizarEscalar.Enabled = true;
                }
            }


        private void RecogerElementosFinales(VGCore.Shapes objetos, bool dentroPowerClip, double[] limite, bool aplanar,
            List<VGCore.Shape> textos, List<VGCore.Shape> grupos,
            List<Tuple<VGCore.Shape, double[]>> bitmaps, List<VGCore.Shape> clips, Action<VGCore.Shape> informar)
            {
            // Un solo recorrido, sin validar previamente cada objeto ni entrar
            // en el contenido de los PowerClips que se rasterizarán completos.
            int cantidad = objetos.Count;
            for (int i = 1; i <= cantidad; i++)
                {
                VGCore.Shape objeto = objetos[i];
                informar(objeto);
                VGCore.PowerClip powerClip = objeto.PowerClip;
                if (aplanar && powerClip != null)
                    {
                    clips.Add(objeto);
                    continue;
                    }
                VGCore.cdrShapeType tipo = objeto.Type;
                if (tipo == VGCore.cdrShapeType.cdrTextShape) textos.Add(objeto);
                if (tipo == VGCore.cdrShapeType.cdrBitmapShape &&
                    (limite == null || (limite[2] > limite[0] && limite[3] > limite[1])))
                    bitmaps.Add(Tuple.Create(objeto, limite));
                if (powerClip != null)
                    {
                    double x = objeto.CenterX, y = objeto.CenterY;
                    double ancho = objeto.SizeWidth, alto = objeto.SizeHeight;
                    double[] marco = { x - ancho / 2, y - alto / 2, x + ancho / 2, y + alto / 2 };
                    if (limite != null)
                        {
                        marco[0] = Math.Max(marco[0], limite[0]); marco[1] = Math.Max(marco[1], limite[1]);
                        marco[2] = Math.Min(marco[2], limite[2]); marco[3] = Math.Min(marco[3], limite[3]);
                        }
                    RecogerElementosFinales(powerClip.Shapes, true, marco, aplanar, textos, grupos, bitmaps, clips, informar);
                    }
                else if (tipo == VGCore.cdrShapeType.cdrGroupShape)
                    {
                    RecogerElementosFinales(objeto.Shapes, dentroPowerClip, limite, aplanar, textos, grupos, bitmaps, clips, informar);
                    if (!dentroPowerClip) grupos.Add(objeto);
                    }
                }
            }

        private string DescribirObjetoFinal(VGCore.Shape objeto)
            {
            string nombre = objeto.Name;
            return (string.IsNullOrWhiteSpace(nombre) ? "Objeto sin nombre" : nombre) +
                " (ID " + Convert.ToString(objeto.StaticID) + ")";
            }

        private VGCore.Shape RecortarBitmapFinal(VGCore.Shape imagen, double[] marco, VGCore.Layer capa)
            {
            double izquierda = imagen.CenterX - imagen.SizeWidth / 2, abajo = imagen.CenterY - imagen.SizeHeight / 2;
            double derecha = imagen.CenterX + imagen.SizeWidth / 2, arriba = imagen.CenterY + imagen.SizeHeight / 2;
            double tolerancia = Math.Max(imagen.SizeWidth, imagen.SizeHeight) * 1e-8;
            if (izquierda >= marco[0] - tolerancia && abajo >= marco[1] - tolerancia &&
                derecha <= marco[2] + tolerancia && arriba <= marco[3] + tolerancia) return imagen;
            VGCore.Shape rectangulo = null;
            try
                {
                rectangulo = capa.CreateRectangle2(marco[0], marco[1], marco[2] - marco[0], marco[3] - marco[1]);
                // El bitmap no ofrece una curva copiable en todas las versiones
                // de Corel. Intersectar directamente, conservando el original
                // hasta comprobar el resultado.
                VGCore.Shape recorte = rectangulo.Intersect(imagen, true, true);
                if (recorte == null) return imagen;
                if (recorte.Type != VGCore.cdrShapeType.cdrBitmapShape)
                    throw new InvalidOperationException("CorelDRAW no devolvió un bitmap al intersectar el recorte.");
                recorte.OrderFrontOf(imagen);
                recorte.Name = imagen.Name;
                recorte.Bitmap.Crop();
                imagen.Delete();
                return recorte;
                }
            finally
                {
                if (rectangulo != null) rectangulo.Delete();
                }
            }

        private VGCore.Shape BuscarContenidoFinal(VGCore.Shape clip, string id)
            {
            VGCore.Shapes contenidos = clip.PowerClip.Shapes;
            for (int i = 1; i <= contenidos.Count; i++)
                {
                VGCore.Shape contenido = contenidos[i];
                if (Convert.ToString(contenido.StaticID) == id) return contenido;
                }
            return null;
            }

        private void AplanarContenidoFinal(VGCore.Shape clip, Action<string> informar)
            {
            string identificacion = clip.Name + " (ID " + Convert.ToString(clip.StaticID) + ")";
            string etapa = "Comprobando el contenido original";
            try
                {
                if (clip.PowerClip.Shapes.Count == 0) return;
                // No conservar referencias a los hijos: Corel puede invalidarlas
                // al duplicar, rasterizar o insertar contenido en el PowerClip.
                etapa = "Rasterizando la copia visible en CMYK a 100 ppp";
                informar(etapa);
                VGCore.Shape temporal = clip.Duplicate(0, 0);
                temporal.Outline.SetNoOutline();
                VGCore.Shape imagen = temporal.ConvertToBitmapEx(VGCore.cdrImageType.cdrCMYKColorImage, false, true, 100);
                if (imagen == null || imagen.Type != VGCore.cdrShapeType.cdrBitmapShape ||
                    !(imagen.SizeWidth > 0) || !(imagen.SizeHeight > 0))
                    throw new InvalidOperationException("CorelDRAW no devolvió una imagen válida. No se continuará con el borrado.");

                imagen.Name = "TITHOR_CONTENIDO_FINAL";
                etapa = "Insertando y comprobando la nueva imagen";
                informar(etapa);
                imagen.AddToPowerClip(clip, VGCore.cdrTriState.cdrFalse);
                string idImagen = Convert.ToString(imagen.StaticID);

                if (BuscarContenidoFinal(clip, idImagen) == null)
                    throw new InvalidOperationException("La imagen nueva no está dentro del PowerClip. No se continuará eliminando contenido.");

                while (clip.PowerClip.Shapes.Count > 1)
                    {
                    // Obtener solo el siguiente hijo actual. Evitar recorrer todos
                    // los hijos por cada borrado (antes el coste era cuadrático).
                    VGCore.Shapes contenidos = clip.PowerClip.Shapes;
                    int cantidadAnterior = contenidos.Count;
                    VGCore.Shape anterior = contenidos[1];
                    if (Convert.ToString(anterior.StaticID) == idImagen) anterior = contenidos[2];

                    string idAnterior = Convert.ToString(anterior.StaticID);
                    etapa = "Retirando contenido anterior ID " + idAnterior;
                    informar(etapa);
                    try { anterior.Delete(); }
                    catch (System.Runtime.InteropServices.COMException errorBorrado) when (errorBorrado.HResult == unchecked((int)0x80004005))
                        {
                        // Algunos efectos eliminan objetos asociados. Solo aceptar
                        // el error si el objeto ya salió y la imagen sigue dentro.
                        if (BuscarContenidoFinal(clip, idAnterior) != null ||
                            BuscarContenidoFinal(clip, idImagen) == null)
                            throw;
                        }
                    if (clip.PowerClip.Shapes.Count >= cantidadAnterior)
                        throw new InvalidOperationException("CorelDRAW no retiró el contenido anterior. Se detuvo la limpieza.");
                    }

                etapa = "Verificando el resultado final";
                informar(etapa);
                VGCore.Shape resultado = BuscarContenidoFinal(clip, idImagen);
                if (clip.PowerClip.Shapes.Count != 1 || resultado == null ||
                    resultado.Type != VGCore.cdrShapeType.cdrBitmapShape)
                    throw new InvalidOperationException("El PowerClip no quedó con una única imagen. Se revertirá la operación.");
                }
            catch (Exception ex)
                {
                throw new InvalidOperationException("No se pudo finalizar el PowerClip " + identificacion +
                    ". Etapa: " + etapa + ". HRESULT: 0x" + ex.HResult.ToString("X8") + ". " + ex.Message, ex);
                }
            }

        private void btnFinalizarEscalar_Click(object sender, EventArgs e)
            {
            if (!btnAnalizarEscalar.Enabled || !btnAnalizarAcomodo.Enabled) return;
            VGCore.Document documento = null;
            VGCore.Application corel = null;
            bool abierto = false, cambios = false;
            SesionCorel sesion = null;
            bool temporizador = tmrConexionCorel.Enabled;
            bool aplicarHabilitado = btnAplicarEscalar.Enabled;
            bool acomodarHabilitado = btnAcomodarElementos.Enabled;
            bool terminado = false;
            int actual = 0, total = 0;
            string pasoActual = "Buscando TITHOR_PRODUCCION en la página activa";
            var relojEstado = System.Diagnostics.Stopwatch.StartNew();
            Action<string, bool> informar = (paso, forzar) =>
                {
                pasoActual = paso;
                // Actualizar siempre el diagnóstico; limitar solo el repintado
                // de preparaciones/borrados rápidos para no ralentizar Corel.
                if (forzar || relojEstado.ElapsedMilliseconds >= 100)
                    {
                    lblEstadoAcomodar.Text = paso;
                    lblEstadoAcomodar.Refresh();
                    relojEstado.Restart();
                    }
                };
            lblEstadoAcomodar.ResetForeColor();
            try
                {
                documento = DocumentoActivoEscalar();
                corel = ObtenerCorel();
                VGCore.Layer capa = null;
                for (int i = 1; i <= documento.ActivePage.Layers.Count; i++)
                    {
                    VGCore.Layer candidata = documento.ActivePage.Layers[i];
                    if (string.Equals(candidata.Name, NombresCorel.CapaProduccion, StringComparison.OrdinalIgnoreCase))
                        { capa = candidata; break; }
                    }
                if (capa == null || capa.Shapes.Count == 0)
                    throw new InvalidOperationException("No hay moldes en TITHOR_PRODUCCION en la página activa.");
                if (!capa.Editable) throw new InvalidOperationException("La capa TITHOR_PRODUCCION está bloqueada.");
                bool aplanar = chkConvertirTodoBitmap.Checked;
                if (MessageBox.Show(this,
                    "Este es el paso final: hágalo después de acomodar las piezas.\n\nSe convertirán los textos a curvas y se desagruparán los moldes de TITHOR_PRODUCCION en la página activa.\n\nLos textos dejarán de ser editables y se limpiarán las tareas de escalado. También se recortará el excedente dentro de los PowerClips y todas las imágenes de esta capa se convertirán a CMYK a 100 ppp.\n¿Desea finalizar?",
                    "Confirmar finalización" + (aplanar ? " — contenido a bitmap CMYK 100 ppp" : ""), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
                btnFinalizarEscalar.Enabled = false;
                btnAnalizarEscalar.Enabled = false;
                btnAplicarEscalar.Enabled = false;
                btnAnalizarAcomodo.Enabled = false;
                btnAcomodarElementos.Enabled = false;
                tmrConexionCorel.Stop();
                sesion = SesionCorel.Iniciar(corel);
                informar("Preparando Finalizar: TITHOR_PRODUCCION", true);
                MostrarProgresoOperacion(prgAcomodar, 0, 0);
                var textos = new List<VGCore.Shape>();
                var grupos = new List<VGCore.Shape>();
                var bitmaps = new List<Tuple<VGCore.Shape, double[]>>();
                var clipsFinales = new List<VGCore.Shape>();
                RecogerElementosFinales(capa.Shapes, false, null, aplanar, textos, grupos, bitmaps, clipsFinales,
                    objeto => informar("Preparando: " + DescribirObjetoFinal(objeto), false));
                total = textos.Count + grupos.Count + bitmaps.Count + clipsFinales.Count;
                if (total == 0)
                    {
                    MostrarProgresoOperacion(prgAcomodar, 0, 1);
                    informar("No hay elementos pendientes de finalizar.", true);
                    return;
                    }
                documento.BeginCommandGroup("Tithor - Textos a curvas y separar moldes");
                abierto = true;
                MostrarProgresoOperacion(prgAcomodar, 0, total);
                int recortados = 0;
                foreach (VGCore.Shape clip in clipsFinales)
                    {
                    string objetoActual = "[" + (actual + 1) + "/" + total + "] PowerClip: " + DescribirObjetoFinal(clip);
                    informar(objetoActual, true);
                    cambios = true;
                    AplanarContenidoFinal(clip, paso => informar(objetoActual + " — " + paso,
                        !paso.StartsWith("Retirando contenido", StringComparison.Ordinal)));
                    MostrarProgresoOperacion(prgAcomodar, ++actual, total);
                    }
                foreach (var entrada in bitmaps)
                    {
                    cambios = true;

                    // Normalizar también los bitmaps sin PowerClip de esta capa.
                    VGCore.Shape imagen = entrada.Item1;
                    string objetoActual = "[" + (actual + 1) + "/" + total + "] Imagen: " + DescribirObjetoFinal(imagen);
                    if (entrada.Item2 != null)
                        {
                        informar(objetoActual + " — Recortando excedente", true);
                        VGCore.Shape recorte = RecortarBitmapFinal(imagen, entrada.Item2, capa);
                        if (!EscaladorPowerClip.MismoObjetoCom(imagen, recorte)) recortados++;
                        imagen = recorte;
                        }
                    informar(objetoActual + " — Convirtiendo a CMYK", true);
                    imagen.Bitmap.ConvertTo(VGCore.cdrImageType.cdrCMYKColorImage);
                    informar(objetoActual + " — Remuestreando a 100 ppp", true);
                    imagen.Bitmap.Resample(0, 0, true, 100, 100);
                    // Resample conserva el tamaño físico. No volver a llamar a
                    // SetSize sobre la referencia COM recién remuestreada.
                    MostrarProgresoOperacion(prgAcomodar, ++actual, total);
                    }
                foreach (VGCore.Shape texto in textos)
                    {
                    informar("[" + (actual + 1) + "/" + total + "] Texto: " + DescribirObjetoFinal(texto) + " — Convirtiendo a curvas", true);
                    cambios = true;
                    texto.ConvertToCurves();
                    MostrarProgresoOperacion(prgAcomodar, ++actual, total);
                    }
                foreach (VGCore.Shape grupo in grupos)
                    {
                    informar("[" + (actual + 1) + "/" + total + "] Grupo: " + DescribirObjetoFinal(grupo) + " — Separando", true);
                    cambios = true;
                    grupo.Ungroup();
                    MostrarProgresoOperacion(prgAcomodar, ++actual, total);
                    }
                informar("Cerrando la operación Finalizar", true);
                documento.EndCommandGroup();
                abierto = false;
                terminado = true;
                // Los grupos del pedido ya no existen; descartar sus referencias.
                documentoEscalar = null;
                firmaEscalar = null;
                modoGuiadoEscalar = false;
                tareasEscalar.Clear();
                tareasLoteEscalar.Clear();
                cboTareaEscalar.DataSource = null;
                cboTareaEscalar.Items.Clear();
                dgvEscalar.Rows.Clear();
                lblEstadoEscalar.Text = "Pedido finalizado.";
                // Finalizar es el último paso: descartar un análisis sin aplicar, pero
                // conservar en pantalla la tabla y el alto del acomodo ya hecho.
                resultadoAcomodoActual = null;
                documentoAcomodoActual = null;
                lblEstadoAcomodar.Text = "Pedido finalizado: " + clipsFinales.Count + " PowerClips con contenido unificado; " + textos.Count + " textos convertidos; " + recortados + " mapas de bits recortados; " + bitmaps.Count + " imágenes en CMYK a 100 ppp.";
                }
            catch (Exception ex)
                {
                string puntoFallo = pasoActual;
                string detalle = "Se detuvo en: " + puntoFallo + "\n" + ex.Message + "\n" +
                    RegistroDiagnostico.Guardar(ex, "Finalizar; completados=" + actual + "/" + total + "; " + puntoFallo);
                try
                    {
                    if (abierto) { documento.EndCommandGroup(); abierto = false; }
                    if (cambios)
                        {
                        documento.Undo();
                        detalle += "\nSe deshicieron los cambios de este intento.";
                        }
                    }
                catch (Exception rollback) { detalle += "\nNo se pudo revertir: " + rollback.Message; }
                MostrarProgresoOperacion(prgAcomodar, actual, Math.Max(1, total));
                informar("Detenido en: " + puntoFallo, true);
                MessageBox.Show(this, detalle, "Curvas y separar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            finally
                {
                sesion?.Dispose();
                if (temporizador) tmrConexionCorel.Start();
                btnFinalizarEscalar.Enabled = true;
                btnAnalizarEscalar.Enabled = true;
                btnAplicarEscalar.Enabled = !terminado && aplicarHabilitado;
                btnAnalizarAcomodo.Enabled = true;
                btnAcomodarElementos.Enabled = !terminado && acomodarHabilitado;
                }
            if (terminado)
                MessageBox.Show(this, "Pedido finalizado: textos convertidos a curvas y moldes separados.\nPuede deshacer esta operación con Ctrl+Z en CorelDRAW.", "Proceso terminado", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

        private void btnAplicarEscalar_Click(object sender, EventArgs e)
            {
            if (!modoGuiadoEscalar)
                {
                MessageBox.Show(
                    this,
                    "Analice primero el pedido desde Moldes y después analice el documento en Escalar.",
                    "Escalar",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
                }

            if (chkReemplazoPorLote.Checked)
                AplicarLoteGuiado();
            else
                AplicarTareaGuiada();
            }
        }
    }