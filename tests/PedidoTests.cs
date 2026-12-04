using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using TithorAutomation.Modelos;
using TithorAutomation.Servicios;

internal static class PedidoTests
{
    private static int comprobaciones;
    private static void Exigir(bool condicion, string mensaje)
    {
        comprobaciones++;
        if (!condicion) throw new Exception(mensaje);
    }
    private static void Rechazar(Action accion, string mensaje)
    {
        bool rechazado = false;
        try { accion(); } catch (InvalidOperationException) { rechazado = true; }
        Exigir(rechazado, mensaje);
    }

    public static void Ejecutar()
    {
        VariantesMockup();
        NormalizacionTexto();
        AnidadoPorForma();
        CantidadesExcel();
        PersonalizacionFundasDesdeExcel();
        Identificadores();
        PlanesFundas();
        TallasFundasDesdeCatalogo();
        PlanesCamisetas();
        CortesCamisetasDesdeCatalogo();
        TiposShortDesdeCatalogo();
        Console.WriteLine("PASS: " + comprobaciones + " comprobaciones de pedidos, cantidades y nombres.");
    }

    private static void VariantesMockup()
    {
        var catalogo = new Mockup { Codigo = "camisetas_deportivas",
            Variantes = "clasico_varon_redondo\nclasico_varon_espalda\nranglan_dama_frente_camisero\nranglan_mujer_espalda\n" };
        var variantes = catalogo.ObtenerVariantes();
        Exigir(catalogo.EsCamiseta && variantes.Count == 4, "El catálogo conserva las variantes después de persistirlas.");
        var frente = variantes.Single(x => x.Cuello == "camisero");
        Exigir(frente.Tipo == "ranglan" && frente.Corte == "mujer", "Dama y Mujer deben corresponder al mismo corte.");
        Exigir(variantes.Any(x => x.Tipo == frente.Tipo && x.Corte == frente.Corte && x.EsEspalda), "El frente de Dama encuentra su espalda Mujer.");
        Exigir(VarianteMockupCamiseta.DesdeCodigo("clasico_varon") == null, "Un nombre incompleto no debe ser una variante.");
        Exigir(VarianteMockupCamiseta.DesdeCodigo("manga_corta_derecha") == null, "Una pieza no debe confundirse con un grupo.");
        var opciones = new OpcionesMockupCamiseta();
        Exigir(opciones.Tipo == "clasico" && opciones.Corte == "varon" && opciones.Cuello == "redondo", "La vista genérica debe usar clásico varón redondo.");
    }

    private static void AnidadoPorForma()
    {
        // Una L de 100x100 deja un hueco de 50x50: el cuadrado de 45 debe entrar en él.
        var ele = new PiezaAnidar { Orden = 1, Ancho = 100, Alto = 100, Contornos = new List<PuntoMm[]> { new[] {
            new PuntoMm(0, 0), new PuntoMm(100, 0), new PuntoMm(100, 50), new PuntoMm(50, 50), new PuntoMm(50, 100), new PuntoMm(0, 100) } } };
        var cuadrado = new PiezaAnidar { Orden = 2, Ancho = 45, Alto = 45 };
        ResultadoAnidado encaje = AnidadorFormas.Anidar(new List<PiezaAnidar> { ele, cuadrado }, 100, 0, false);
        Exigir(encaje.Colocaciones.Count == 2, "El anidado coloca todas las piezas.");
        Exigir(encaje.AltoTotal <= 100.5, "El cuadrado entra en el hueco de la L (alto " + encaje.AltoTotal + ").");
        Exigir(encaje.Colocaciones.Values.All(x => !x.Rotada), "Sin giro permitido no se rota ninguna pieza.");

        var larga = new PiezaAnidar { Orden = 1, Ancho = 150, Alto = 50 };
        Rechazar(() => AnidadorFormas.Anidar(new List<PiezaAnidar> { larga }, 100, 0, false), "Una pieza más ancha que el rollo sin giro se rechaza.");
        ColocacionAnidada girada = AnidadorFormas.Anidar(new List<PiezaAnidar> { larga }, 100, 0, true).Colocaciones[larga];
        Exigir(girada.Rotada && Math.Abs(girada.Ancho - 50) < 0.001 && Math.Abs(girada.Alto - 150) < 0.001, "Con giro, la pieza larga se gira 90 grados.");

        // Rectángulos al azar: dentro del rollo, sin solaparse y con la separación pedida.
        var azar = new Random(7);
        var piezas = new List<PiezaAnidar>();
        for (int i = 0; i < 30; i++)
            piezas.Add(new PiezaAnidar { Orden = i, Ancho = 50 + azar.Next(400), Alto = 50 + azar.Next(400) });
        const double separacion = 10;
        ResultadoAnidado azarResultado = AnidadorFormas.Anidar(piezas, 1600, separacion, true, 20);
        var lista = azarResultado.Colocaciones.Values.ToList();
        Exigir(lista.Count == piezas.Count, "El anidado coloca las 30 piezas.");
        Exigir(lista.All(x => x.X >= 0 && x.X + x.Ancho <= 1600 + 0.001), "Todas las piezas quedan dentro del ancho.");
        bool solape = false;
        for (int i = 0; i < lista.Count; i++)
            for (int j = i + 1; j < lista.Count; j++)
            {
                ColocacionAnidada a = lista[i], b = lista[j];
                if (a.X < b.X + b.Ancho + separacion - 0.001 && b.X < a.X + a.Ancho + separacion - 0.001 &&
                    a.Y < b.Y + b.Alto + separacion - 0.001 && b.Y < a.Y + a.Alto + separacion - 0.001)
                    solape = true;
            }
        Exigir(!solape, "Ninguna pieza se solapa ni queda a menos de la separación.");
    }

    private static void NormalizacionTexto()
    {
        Exigir(TextoNormalizado.Codigo("  Talla Camiseta ") == "talla_camiseta", "Los espacios se convierten en un solo guion bajo.");
        Exigir(TextoNormalizado.Codigo("Diseño") == "diseno", "Las tildes y la ñ se eliminan.");
        Exigir(TextoNormalizado.Codigo("--Manga  Larga--") == "manga_larga", "Los separadores repetidos y de los extremos se eliminan.");
        Exigir(TextoNormalizado.Codigo("   ") == string.Empty, "Un texto vacío queda vacío.");
        Exigir(AnalizadorMasterCorel.NormalizarCodigo("Número") == TextoNormalizado.Codigo("Número"), "El catálogo y el Excel usan la misma regla.");
    }

    private static void CantidadesExcel()
    {
        string archivo = Path.Combine(Path.GetTempPath(), "tithor-test-" + Guid.NewGuid().ToString("N") + ".xlsx");
        CultureInfo anterior = CultureInfo.CurrentCulture;
        try
        {
            using (var libro = new XLWorkbook())
            {
                var hoja = libro.AddWorksheet("Detalle de Fundas");
                hoja.Cell(1, 1).Value = "Diseño";
                hoja.Cell(1, 2).Value = "Talla";
                hoja.Cell(1, 3).Value = "Cantidad";
                for (int fila = 2; fila <= 13; fila++)
                {
                    hoja.Cell(fila, 1).Value = "Prueba";
                    hoja.Cell(fila, 2).Value = "S";
                }
                hoja.Cell(2, 3).Value = "1,5";
                hoja.Cell(3, 3).Value = "1.5";
                hoja.Cell(4, 3).Value = 1.5;
                hoja.Cell(4, 3).Style.NumberFormat.Format = "0";
                hoja.Cell(5, 3).Value = 1500;
                hoja.Cell(5, 3).Style.NumberFormat.Format = "#,##0.00";
                hoja.Cell(6, 3).Value = " 12 ";
                hoja.Cell(7, 3).Value = 0;
                hoja.Cell(8, 3).Value = -1;
                hoja.Cell(9, 3).Value = 2147483648d;
                hoja.Cell(10, 3).FormulaA1 = "2+3";
                hoja.Cell(11, 3).Value = true;
                hoja.Cell(12, 3).Value = new DateTime(2026, 1, 1);
                hoja.Cell(13, 3).FormulaA1 = "3/2";
                libro.SaveAs(archivo);
            }
            foreach (string cultura in new[] { "en-US", "es-PE", "es-ES" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultura);
                var resultado = new LectorPedidoFundas().Analizar(1, "FUNDAS", archivo);
                foreach (var linea in resultado.Lineas)
                {
                    int esperado = linea.NumeroFila == 5 ? 1500 : linea.NumeroFila == 6 ? 12 : linea.NumeroFila == 10 ? 5 : 0;
                    Exigir(linea.Procesable == (esperado > 0), "Aceptación incorrecta en " + cultura + ", fila " + linea.NumeroFila);
                    if (esperado > 0) Exigir(linea.Cantidad == esperado, "Cantidad alterada por formato/cultura");
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = anterior;
            if (File.Exists(archivo)) File.Delete(archivo);
        }
    }


    private static void PersonalizacionFundasDesdeExcel()
    {
        string archivo = Path.Combine(Path.GetTempPath(), "tithor-personalizacion-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using (var libro = new XLWorkbook())
            {
                var hoja = libro.AddWorksheet("Detalle de Fundas");
                string[] columnas = { "Diseño", "Talla", "Cantidad", "Nombre", "Números" };
                for (int i = 0; i < columnas.Length; i++) hoja.Cell(1, i + 1).Value = columnas[i];
                int[] cantidades = { 9, 2, 3, 2, 1, 2 };
                string[] nombres = { "", "Test", " Ana, Luis ", "Uno,Dos", "", "Ana,Ana" };
                string[] numeros = { "1,2,3,4,5,6,7,8,9", "", "07,008", "0,10", "", "5,6" };
                for (int i = 0; i < cantidades.Length; i++)
                {
                    hoja.Cell(i + 2, 1).Value = "Alianza";
                    hoja.Cell(i + 2, 2).Value = "S";
                    hoja.Cell(i + 2, 3).Value = cantidades[i];
                    hoja.Cell(i + 2, 4).Value = nombres[i];
                    hoja.Cell(i + 2, 5).Value = numeros[i];
                }
                libro.SaveAs(archivo);
            }
            var lector = new LectorPedidoFundas();
            var pedido = lector.Analizar(1, "FUNDAS", archivo);
            var planificador = new PlanificadorFundas();
            var plan = planificador.CrearPlan(pedido, CatalogoFundas());
            Exigir(plan.EsValido && plan.TotalMoldes == 19, "La personalización alteró la cantidad de fundas.");
            for (int i = 0; i < 9; i++)
            {
                Exigir(plan.Moldes[i].NumeroUnidad == i + 1, "Se alteró el orden de unidades.");
                Exigir(plan.Moldes[i].ObtenerCampo("numero") == (i + 1).ToString(CultureInfo.InvariantCulture),
                    "No asignó un número por unidad.");
                Exigir(plan.Moldes[i].ObtenerCampo("nombre") == "", "Inventó nombres para la fila de solo números.");
            }
            Exigir(plan.Moldes[9].ObtenerCampo("nombre") == "Test" &&
                plan.Moldes[10].ObtenerCampo("nombre") == "", "Repitió el único nombre en todas las unidades.");
            var pares = plan.Moldes.Where(x => x.FilaExcel == 4).ToList();
            Exigir(pares[0].ObtenerCampo("nombre") == "Ana" && pares[0].ObtenerCampo("numero") == "07",
                "No emparejó nombre 1/número 1 o perdió ceros iniciales.");
            Exigir(pares[1].ObtenerCampo("nombre") == "Luis" && pares[1].ObtenerCampo("numero") == "008",
                "No emparejó nombre 2/número 2.");
            Exigir(pares[2].ObtenerCampo("nombre") == "" && pares[2].ObtenerCampo("numero") == "",
                "Las unidades restantes deben quedar en blanco.");
            Exigir(plan.Moldes.Where(x => x.FilaExcel == 7).Select(x => x.ObtenerCampo("numero")).SequenceEqual(new[] { "5", "6" }),
                "No se deben deduplicar nombres ni reordenar valores.");
            Exigir(plan.Moldes.All(x => !x.Campos.ContainsKey("numeros") && !x.Campos.ContainsKey("nombres")),
                "Quedaron listas plurales en los campos individuales.");

            using (var libro = new XLWorkbook(archivo))
            {
                libro.Worksheet(1).Cell(1, 4).Value = "Nombres";
                libro.Worksheet(1).Cell(1, 5).Value = "Número";
                libro.Save();
            }
            Exigir(planificador.CrearPlan(lector.Analizar(1, "FUNDAS", archivo), CatalogoFundas()).EsValido,
                "No reconoce los encabezados singular/plural con acentos.");

            // Un error debe detener la lectura completa, no saltar la fila.
            var casos = new[]
            {
                new[] { "1", "Ana,Luis", "" },
                new[] { "1", "", "1,2" },
                new[] { "3", "Ana,Luis", "1" },
                new[] { "3", "Ana,,Luis", "" },
                new[] { "3", "Ana,", "" },
                new[] { "3", "", ",1" },
                new[] { "3", "", "1, ,3" }
            };
            foreach (string[] caso in casos)
            {
                using (var libro = new XLWorkbook(archivo))
                {
                    var hoja = libro.Worksheet(1);
                    hoja.Cell(2, 3).Value = int.Parse(caso[0], CultureInfo.InvariantCulture);
                    hoja.Cell(2, 4).Value = caso[1];
                    hoja.Cell(2, 5).Value = caso[2];
                    libro.Save();
                }
                bool rechazado = false;
                try { lector.Analizar(1, "FUNDAS", archivo); }
                catch (InvalidOperationException ex)
                {
                    rechazado = ex.Message.Contains("Fila Excel 2");
                }
                Exigir(rechazado, "No rechazó la lista inválida indicando su fila.");
            }

            // El planificador también valida pedidos construidos sin el lector.
            var incorrecto = new ResultadoAnalisisPedido { CodigoProducto = "FUNDAS" };
            var linea = new LineaPedido { NumeroFila = 12, Diseno = "Equipo", Talla = "S", Cantidad = 1 };
            linea.AgregarCampo("nombre", "Ana,Luis");
            incorrecto.Lineas.Add(linea);
            var planIncorrecto = planificador.CrearPlan(incorrecto, CatalogoFundas());
            Exigir(!planIncorrecto.EsValido && planIncorrecto.Advertencias.Any(x => x.Contains("Fila Excel 12")),
                "El planificador aceptó listas inválidas.");
        }
        finally { if (File.Exists(archivo)) File.Delete(archivo); }
    }

    private static void Identificadores()
    {
        var plan = new PlanProduccion();
        plan.Moldes.Add(new MoldeProduccion { NombreDestino = "prod_f2_u1_gatos_molde_s" });
        CopiadorMoldesCorel.ValidarNombresDisponibles(plan, new[] { "otro_pedido" });
        Rechazar(() => CopiadorMoldesCorel.ValidarNombresDisponibles(plan, new[] { "PROD_F2_U1_GATOS_MOLDE_S" }), "Aceptó copia duplicada");
        plan.Moldes.Add(new MoldeProduccion { NombreDestino = "prod_f2_u1_gatos_molde_s" });
        Rechazar(() => CopiadorMoldesCorel.ValidarNombresDisponibles(plan, new string[0]), "Aceptó nombres repetidos dentro del plan");
        plan.Moldes.Clear();
        plan.Moldes.Add(new MoldeProduccion());
        Rechazar(() => CopiadorMoldesCorel.ValidarNombresDisponibles(plan, new string[0]), "Aceptó nombre vacío");
    }

    private static List<Molde> CatalogoFundas()
    {
        var catalogo = new List<Molde>();
        foreach (string talla in new[] { "s", "m", "l" })
            foreach (string pieza in new[] { "frente", "espalda", "superior", "lateral_izquierdo", "lateral_derecho" })
                catalogo.Add(new Molde { Codigo = "capa__molde_" + talla + "__funda_" + talla + "_" + pieza,
                    NombreObjeto = "funda_" + talla + "_" + pieza, Estado = "Correcto" });
        return catalogo;
    }

    private static void PlanesFundas()
    {
        var pedido = new ResultadoAnalisisPedido { CodigoProducto = "FUNDAS" };
        pedido.Lineas.Add(new LineaPedido { NumeroFila = 2, Diseno = "Gatos", Talla = "S", Cantidad = 2 });
        pedido.Lineas.Add(new LineaPedido { NumeroFila = 3, Diseno = "Perros", Talla = "M", Cantidad = 3 });
        pedido.Lineas.Add(new LineaPedido { NumeroFila = 4, Talla = "S", Cantidad = 5, Procesable = false });
        var catalogo = CatalogoFundas();
        var planificador = new PlanificadorFundas();
        var plan = planificador.CrearPlan(pedido, catalogo);
        Exigir(plan.EsValido && plan.TotalMoldes == 5, "Conteo de fundas incorrecto");
        Exigir(plan.Moldes.Select(x => x.NombreDestino).Distinct().Count() == 5, "Nombres no únicos");
        Exigir(plan.Moldes[1].NumeroUnidad == 2 && plan.Moldes[2].Diseno == "Perros", "Se alteró el orden o diseño");
        catalogo[0].Estado = "Inválido";
        Exigir(!planificador.CrearPlan(pedido, catalogo).EsValido, "Aceptó molde inválido o reutilizó caché obsoleta");
        catalogo.RemoveAt(0);
        Exigir(!planificador.CrearPlan(pedido, catalogo).EsValido, "Aceptó catálogo incompleto");
    }

    private static void TallasFundasDesdeCatalogo()
    {
        string archivo = Path.Combine(Path.GetTempPath(), "tithor-tallas-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using (var libro = new XLWorkbook())
            {
                var hoja = libro.AddWorksheet("Detalle de Fundas");
                hoja.Cell(1, 1).Value = "Diseño";
                hoja.Cell(1, 2).Value = "Talla";
                hoja.Cell(1, 3).Value = "Cantidad";
                string[] tallas = { " xl ", "ESPECIAL", "6XL", "" };
                for (int i = 0; i < tallas.Length; i++)
                {
                    hoja.Cell(i + 2, 1).Value = "Prueba";
                    hoja.Cell(i + 2, 2).Value = tallas[i];
                    hoja.Cell(i + 2, 3).Value = 2;
                }
                libro.SaveAs(archivo);
            }
            var lector = new LectorPedidoFundas();
            var pedido = lector.Analizar(1, "FUNDAS", archivo);
            Exigir(pedido.Lineas.Take(3).All(x => x.Procesable), "El lector conserva una lista fija de tallas");
            Exigir(!pedido.Lineas[3].Procesable, "Aceptó talla vacía");
            var catalogo = new List<Molde>();
            foreach (string talla in new[] { "xl", "especial" })
                foreach (string pieza in new[] { "frente", "espalda", "lateral_izquierdo", "lateral_derecho", "superior" })
                    catalogo.Add(new Molde { Codigo = "moldes_fundas__molde_" + talla + "__" + pieza,
                        NombreObjeto = pieza, Talla = talla.ToUpperInvariant(), Capa = "Moldes Fundas", Estado = "Correcto" });
            var planificador = new PlanificadorFundas();
            planificador.ValidarCatalogo(pedido, catalogo);
            Exigir(pedido.Lineas[0].Procesable && pedido.Lineas[1].Procesable, "No reconoce tallas nuevas sincronizadas");
            Exigir(!pedido.Lineas[2].Procesable, "Aceptó talla ausente del catálogo");
            var plan = planificador.CrearPlan(pedido, catalogo);
            Exigir(plan.EsValido && plan.TotalMoldes == 4, "No planificó las tallas del catálogo");
            Exigir(plan.Moldes[0].CodigoMolde == "molde_xl" && plan.Moldes[2].CodigoMolde == "molde_especial", "Grupo de talla incorrecto");
            Exigir(plan.Moldes.All(x => x.PiezasIncluidas.Count == 5), "Omitió piezas del grupo");

            var sinSuperior = catalogo.Where(x => !(x.Talla == "XL" && x.NombreObjeto == "superior")).ToList();
            var pedidoIncompleto = lector.Analizar(1, "FUNDAS", archivo);
            Exigir(!planificador.CrearPlan(pedidoIncompleto, sinSuperior).EsValido, "Permitió copiar fundas sin superior");
            planificador.ValidarCatalogo(pedidoIncompleto, sinSuperior);
            Exigir(!pedidoIncompleto.Lineas[0].Procesable && pedidoIncompleto.Lineas[0].Estado == "Con error", "No marcó el error de superior ausente");
            Exigir(pedidoIncompleto.Lineas[0].MensajeCompleto.Contains("falta superior"), "No identificó la pieza superior en observaciones");
            Exigir(pedidoIncompleto.Lineas[1].Procesable, "Invalidó otra talla completa");

            // Una talla de otro tipo de molde no habilita esa talla para Fundas.
            foreach (Molde molde in catalogo) molde.Capa = "Moldes Clasico Varon";
            var otroPedido = lector.Analizar(1, "FUNDAS", archivo);
            planificador.ValidarCatalogo(otroPedido, catalogo);
            Exigir(!otroPedido.Lineas[0].Procesable, "Aceptó una talla de otra capa");
        }
        finally { if (File.Exists(archivo)) File.Delete(archivo); }
    }


    private static void TiposShortDesdeCatalogo()
    {
        foreach (string capa in new[] { "Molde Short Plizada", "Moldes Short Plizada", "Short Plizada" })
        foreach (string tipo in new[] { "plizada", "short_plizada" })
        {
            var pedido = new ResultadoAnalisisPedido { CodigoProducto = "CAMISETAS" };
            var catalogo = new List<Molde>();
            foreach (string talla in new[] { "XS", "S", "M", "L", "16", "XL" })
            {
                var linea = new LineaPedido { NumeroFila = pedido.Lineas.Count + 2, Diseno = "Azul", Cantidad = 1 };
                linea.AgregarCampo("prenda", "solo_short");
                linea.AgregarCampo("tipo_short", tipo);
                linea.AgregarCampo("talla_short", talla);
                pedido.Lineas.Add(linea);
                foreach (string pieza in new[] { "falda_frente", "falda_espalda", "pretina" })
                    catalogo.Add(new Molde { Codigo = capa + "__molde_" + talla + "__" + pieza,
                        Capa = capa, Talla = talla, NombreObjeto = pieza, Estado = "Correcto" });
            }
            var planificador = new PlanificadorCamisetas();
            var plan = planificador.CrearPlan(pedido, catalogo);
            Exigir(plan.EsValido && plan.TotalMoldes == 6, "No reconoce " + tipo + " en " + capa);
            Exigir(plan.Moldes.All(x => x.PiezasIncluidas.Count == 3 && x.CapaMaster == capa),
                "Debe conservar todas las piezas y la capa original del tipo nuevo.");
            catalogo.RemoveAll(x => x.Talla == "XL");
            Exigir(!planificador.CrearPlan(pedido, catalogo).EsValido, "Aceptó una talla ausente.");
            foreach (Molde molde in catalogo) molde.Capa = "Molde Short Basket";
            Exigir(!planificador.CrearPlan(pedido, catalogo).EsValido, "Confundió tipos distintos de short.");
        }
    }


    private static void CortesCamisetasDesdeCatalogo()
    {
        string archivo = Path.Combine(Path.GetTempPath(), "tithor-cortes-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            string[] cortes = { "porrista", "varon", "dama", "entallado" };
            string[] capas = { "Moldes Ranglan Porrista", "Moldes Ranglan Varon", "Moldes Ranglan Mujer", "Moldes Ranglan Entallado" };
            string[] tallas = { "s", "m", "l", "16", "xs" };
            var catalogo = new List<Molde>();
            for (int i = 0; i < cortes.Length; i++)
            foreach (string talla in tallas)
            foreach (string pieza in new[] { "frente_cuello_v", "espalda", "manga_larga_izquierda", "manga_larga_derecha" })
                catalogo.Add(new Molde { Codigo = capas[i] + "__molde_" + talla + "__" + pieza,
                    NombreObjeto = pieza, Talla = talla.ToUpperInvariant(), Capa = capas[i], Estado = "Correcto" });
            foreach (string talla in tallas)
            foreach (string pieza in new[] { "falda_frente", "falda_espalda", "pretina" })
                catalogo.Add(new Molde { Codigo = "molde_short_plizada__molde_" + talla + "__" + pieza,
                    NombreObjeto = pieza, Talla = talla.ToUpperInvariant(), Capa = "Molde Short Plizada", Estado = "Correcto" });

            using (var libro = new XLWorkbook())
            {
                var hoja = libro.AddWorksheet("Detalle de Camisetas");
                string[] columnas = { "N°", "Diseño", "Prenda", "Nombre", "Numero", "Talla Camiseta",
                    "Modelo", "Corte", "Manga", "Cuello", "Tipo Short", "Talla Short" };
                for (int i = 0; i < columnas.Length; i++) hoja.Cell(1, i + 1).Value = columnas[i];
                int fila = 2;
                foreach (string corte in cortes)
                foreach (string talla in tallas)
                {
                    hoja.Cell(fila, 1).Value = fila - 1;
                    hoja.Cell(fila, 2).Value = "Azul";
                    hoja.Cell(fila, 3).Value = "camiseta_short";
                    hoja.Cell(fila, 4).Value = "FCEC";
                    hoja.Cell(fila, 6).Value = talla;
                    hoja.Cell(fila, 7).Value = "ranglan";
                    hoja.Cell(fila, 8).Value = corte;
                    hoja.Cell(fila, 9).Value = "larga";
                    hoja.Cell(fila, 10).Value = "v";
                    hoja.Cell(fila, 11).Value = "plizada";
                    hoja.Cell(fila, 12).Value = talla;
                    fila++;
                }
                libro.SaveAs(archivo);
            }
            var pedido = new LectorPedidoCamisetas().Analizar(1, "CAMISETAS", archivo);
            Exigir(pedido.Lineas.Count == 20 && pedido.Lineas.All(x => x.Procesable),
                "El lector debe aceptar Porrista y otros cortes; el número vacío es opcional.");
            var planificador = new PlanificadorCamisetas();
            var plan = planificador.CrearPlan(pedido, catalogo);
            Exigir(plan.EsValido && plan.TotalMoldes == 40, "No generó camisetas y shorts para los nuevos cortes.");
            for (int i = 0; i < pedido.Lineas.Count; i++)
            {
                var camiseta = plan.Moldes[i * 2];
                var shortPedido = plan.Moldes[i * 2 + 1];
                Exigir(camiseta.CapaMaster == capas[i / tallas.Length],
                    "Mezcló cortes al buscar molde o al reutilizar la selección.");
                Exigir(shortPedido.CapaMaster == "Molde Short Plizada", "El corte de camiseta alteró la selección del short.");
                Exigir(camiseta.PiezasIncluidas.Count == 4 && camiseta.PiezasIncluidas.Contains("manga_larga_izquierda"),
                    "El corte nuevo debe conservar las piezas de cuello V y manga larga.");
            }
            Exigir(EscaladorPowerClip.ObtenerCorteEscalar(plan.Moldes[0]) == "Porrista",
                "El escalador debe agrupar Porrista separadamente.");
            Exigir(EscaladorPowerClip.ObtenerCorteEscalar(plan.Moldes[10]) == "Varón" &&
                EscaladorPowerClip.ObtenerCorteEscalar(plan.Moldes[20]) == "Mujer",
                "Se alteraron los cortes existentes.");
            var sinPorrista = catalogo.Where(x => x.Capa != "Moldes Ranglan Porrista").ToList();
            Exigir(!planificador.CrearPlan(pedido, sinPorrista).EsValido,
                "No debe sustituir Porrista por moldes de Mujer o Varón si falta su capa.");
        }
        finally { if (File.Exists(archivo)) File.Delete(archivo); }
    }

    private static void PlanesCamisetas()
    {
        var catalogo = new List<Molde>();
        foreach (string pieza in new[] { "frente_cuello_v", "frente_cuello_redondo", "espalda", "manga_corta_izquierda", "manga_corta_derecha", "manga_larga_izquierda", "manga_larga_derecha" })
            catalogo.Add(new Molde { Codigo = "clasica__molde_s__" + pieza, NombreObjeto = pieza,
                Talla = "S", Capa = "clasica_varon", Estado = "Correcto" });
        var pedido = new ResultadoAnalisisPedido { CodigoProducto = "CAMISETAS" };
        for (int i = 0; i < 6; i++)
        {
            var linea = new LineaPedido { NumeroFila = i + 2, Cantidad = 1, Diseno = "Equipo" };
            linea.AgregarCampo("prenda", "camiseta");
            linea.AgregarCampo("modelo", "clasica");
            linea.AgregarCampo("corte", "varon");
            linea.AgregarCampo("talla_camiseta", "S");
            linea.AgregarCampo("manga", i % 2 == 0 ? "corta" : "larga");
            linea.AgregarCampo("cuello", i % 2 == 0 ? "v" : "redondo");
            linea.AgregarCampo("nombre", "Jugador " + i);
            pedido.Lineas.Add(linea);
        }
        var planificador = new PlanificadorCamisetas();
        var plan = planificador.CrearPlan(pedido, catalogo);
        Exigir(plan.EsValido && plan.TotalMoldes == 6, "Conteo de camisetas incorrecto");
        for (int i = 0; i < 6; i++)
        {
            Exigir(plan.Moldes[i].PiezasIncluidas.Contains(i % 2 == 0 ? "manga_corta_izquierda" : "manga_larga_izquierda"), "Caché mezcla mangas");
            Exigir(plan.Moldes[i].PiezasIncluidas.Contains(i % 2 == 0 ? "frente_cuello_v" : "frente_cuello_redondo"), "Caché mezcla cuellos");
            Exigir(plan.Moldes[i].ObtenerCampo("nombre") == "Jugador " + i, "Caché mezcla personalización");
        }
        catalogo.RemoveAt(0);
        Exigir(!planificador.CrearPlan(pedido, catalogo).EsValido, "Caché persiste entre pedidos");
    }
}
