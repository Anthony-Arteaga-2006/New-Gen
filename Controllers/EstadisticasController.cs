using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;
using ScottPlot;
using CitasMedicas.Data;
using CitasMedicas.Models;

namespace CitasMedicas.Controllers
{
    [Authorize]
    public class EstadisticasController : Controller
    {
        private readonly ApplicationDbContext _context;

        public EstadisticasController(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var todasLasCitas = await _context.Citas
                .Include(c => c.Paciente)
                .Include(c => c.Medico)
                .ToListAsync();

            var citasActivas = todasLasCitas.Where(c => c.Estado == EstadoCita.Activa).ToList();
            var citasRealizadas = todasLasCitas.Where(c => c.Estado == EstadoCita.Realizada).ToList();
            var citasCanceladas = todasLasCitas.Where(c => c.Estado == EstadoCita.Cancelada).ToList();

            var topPacienteGrupo = todasLasCitas
                .GroupBy(c => c.PacienteId)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            if (topPacienteGrupo != null)
            {
                var paciente = topPacienteGrupo.First().Paciente;
                ViewBag.PacienteRecurrente = paciente?.NombreCompleto ?? "Sin datos";
                ViewBag.PacienteCantidad = topPacienteGrupo.Count();
            }
            else
            {
                ViewBag.PacienteRecurrente = "Sin registros";
                ViewBag.PacienteCantidad = 0;
            }

            var topMedicoGrupo = todasLasCitas
                .Where(c => c.Estado != EstadoCita.Cancelada)
                .GroupBy(c => c.MedicoId)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            if (topMedicoGrupo != null)
            {
                var medico = topMedicoGrupo.First().Medico;
                ViewBag.MedicoTop = medico?.NombreCompleto ?? "Sin datos";
                ViewBag.MedicoEspecialidad = medico?.Especialidad ?? "";
                ViewBag.MedicoCantidad = topMedicoGrupo.Count();
            }
            else
            {
                ViewBag.MedicoTop = "Sin registros";
                ViewBag.MedicoEspecialidad = "-";
                ViewBag.MedicoCantidad = 0;
            }

            var topEspecialidad = todasLasCitas
                .Where(c => c.Medico != null && c.Estado != EstadoCita.Cancelada)
                .GroupBy(c => c.Medico!.Especialidad)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            ViewBag.EspecialidadTop = topEspecialidad?.Key ?? "Sin registros";
            ViewBag.EspecialidadCantidad = topEspecialidad?.Count() ?? 0;

            int totalActivas = citasActivas.Count;
            int totalRealizadas = citasRealizadas.Count;
            int totalCanceladas = citasCanceladas.Count;
            int totalGeneral = todasLasCitas.Count;
            int totalCerradas = totalRealizadas + totalCanceladas;

            ViewBag.TotalActivas = totalActivas;
            ViewBag.TotalRealizadas = totalRealizadas;
            ViewBag.TotalCanceladas = totalCanceladas;
            ViewBag.PorcentajeActivas = totalGeneral > 0 ? Math.Round((double)totalActivas / totalGeneral * 100, 1) : 0;
            ViewBag.PorcentajeRealizadas = totalGeneral > 0 ? Math.Round((double)totalRealizadas / totalGeneral * 100, 1) : 0;
            ViewBag.PorcentajeCanceladas = totalGeneral > 0 ? Math.Round((double)totalCanceladas / totalGeneral * 100, 1) : 0;
            ViewBag.TasaCumplimiento = totalCerradas > 0 ? Math.Round((double)totalRealizadas / totalCerradas * 100, 1) : 0;

            var topMotivo = citasCanceladas
                .Where(c => !string.IsNullOrEmpty(c.MotivoCancelacion))
                .GroupBy(c => c.MotivoCancelacion)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            ViewBag.MotivoCancelacionTop = topMotivo?.Key ?? "Sin cancelaciones";
            ViewBag.MotivoCancelacionCantidad = topMotivo?.Count() ?? 0;

            var medicosDb = await _context.Medicos.ToListAsync();
            ViewBag.ResumenMedicos = medicosDb.Select(m =>
            {
                int act = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Activa);
                int real = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Realizada);
                int canc = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Cancelada);
                int cerradas = real + canc;

                return new
                {
                    Nombre = m.Nombres + " " + m.Apellidos,
                    Especialidad = m.Especialidad,
                    Activas = act,
                    Realizadas = real,
                    Canceladas = canc,
                    Cumplimiento = cerradas > 0 ? $"{Math.Round((double)real / cerradas * 100, 1)}%" : "—"
                };
            }).ToList();

            return View("~/Views/Home/Estadisticas.cshtml");
        }

        [HttpGet]
        public async Task<IActionResult> ExportarExcel()
        {
            var todasLasCitas = await _context.Citas
                .Include(c => c.Paciente)
                .Include(c => c.Medico)
                .ToListAsync();

            var citasActivas = todasLasCitas.Where(c => c.Estado == EstadoCita.Activa).ToList();
            var citasRealizadas = todasLasCitas.Where(c => c.Estado == EstadoCita.Realizada).ToList();
            var citasCanceladas = todasLasCitas.Where(c => c.Estado == EstadoCita.Cancelada).ToList();

            var topPaciente = todasLasCitas.GroupBy(c => c.PacienteId).OrderByDescending(g => g.Count()).FirstOrDefault();
            var topMedico = todasLasCitas.Where(c => c.Estado != EstadoCita.Cancelada).GroupBy(c => c.MedicoId).OrderByDescending(g => g.Count()).FirstOrDefault();
            var topEspecialidad = todasLasCitas.Where(c => c.Medico != null && c.Estado != EstadoCita.Cancelada).GroupBy(c => c.Medico!.Especialidad).OrderByDescending(g => g.Count()).FirstOrDefault();
            var topMotivo = citasCanceladas.Where(c => !string.IsNullOrEmpty(c.MotivoCancelacion)).GroupBy(c => c.MotivoCancelacion).OrderByDescending(g => g.Count()).FirstOrDefault();

            int totalActivas = citasActivas.Count;
            int totalRealizadas = citasRealizadas.Count;
            int totalCanceladas = citasCanceladas.Count;
            int totalGeneral = todasLasCitas.Count;
            int totalCerradas = totalRealizadas + totalCanceladas;

            double ratioActivas = totalGeneral > 0 ? (double)totalActivas / totalGeneral : 0;
            double ratioRealizadas = totalGeneral > 0 ? (double)totalRealizadas / totalGeneral : 0;
            double ratioCanceladas = totalGeneral > 0 ? (double)totalCanceladas / totalGeneral : 0;
            double ratioCumplimiento = totalCerradas > 0 ? (double)totalRealizadas / totalCerradas : 0;

            var medicosDb = await _context.Medicos.ToListAsync();
            var datosMedicos = medicosDb.Select(m =>
            {
                int act = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Activa);
                int real = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Realizada);
                int canc = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Cancelada);
                int cerradas = real + canc;
                double pct = cerradas > 0 ? Math.Round((double)real / cerradas * 100, 1) : 0;
                return new { Nombre = $"{m.Nombres} {m.Apellidos}", m.Especialidad, Activas = act, Realizadas = real, Canceladas = canc, Cerradas = cerradas, Pct = pct };
            }).ToList();

            using var workbook = new XLWorkbook();

            // =========================================================================
            // PESTAÑA 1: DASHBOARD EJECUTIVO (KPIs + TORTA + BARRAS)
            // =========================================================================
            var wsDash = workbook.Worksheets.Add("Dashboard_Ejecutivo");
            wsDash.ShowGridLines = false;
            ConfigurarEncabezadoInstitucional(wsDash, "CitasMedicas - Tablero Estadístico Ejecutivo",
                $"Generado el {DateTime.Now:dd/MM/yyyy HH:mm} por {User.Identity?.Name ?? "Administrador"}", 11);

            // Tarjetas KPI (Filas 5 a 7)
            CrearTarjetaKpi(wsDash, 5, 1, 2, "TOTAL CITAS", totalGeneral.ToString(), "100% Historial", "#0B4199", "#DBEAFE");
            CrearTarjetaKpi(wsDash, 5, 4, 5, "CITAS ACTIVAS", totalActivas.ToString(), $"{ratioActivas:P1} del total", "#15803D", "#DCFCE7");
            CrearTarjetaKpi(wsDash, 5, 7, 8, "CITAS REALIZADAS", totalRealizadas.ToString(), $"{ratioRealizadas:P1} del total", "#1D4ED8", "#E0E7FF");
            CrearTarjetaKpi(wsDash, 5, 10, 11, "CUMPLIMIENTO EFECTIVO", $"{ratioCumplimiento:P1}", $"{totalRealizadas} de {totalCerradas} cerradas", "#0F766E", "#CCFBF1");

            // Tabla de Distribución de Estados (Filas 9 a 14, Cols A-D)
            wsDash.Cell(9, 1).Value = "DISTRIBUCIÓN POR ESTADO";
            wsDash.Range(9, 1, 9, 4).Merge().Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#0B4199")).Font.SetFontSize(11);

            string[] headEstado = { "Estado", "Cantidad", "Porcentaje", "Impacto" };
            for (int i = 0; i < headEstado.Length; i++)
            {
                var c = wsDash.Cell(10, i + 1);
                c.Value = headEstado[i];
                EstilizarCabeceraTabla(c, "#114EA8");
            }

            var filasEstado = new[]
            {
                ("Activas", totalActivas, ratioActivas, "En agenda próxima", "#DCFCE7", "#15803D"),
                ("Realizadas", totalRealizadas, ratioRealizadas, "Atención completada", "#DBEAFE", "#1D4ED8"),
                ("Canceladas", totalCanceladas, ratioCanceladas, "No concretadas", "#FEE2E2", "#B91C1C")
            };

            for (int i = 0; i < filasEstado.Length; i++)
            {
                int r = 11 + i;
                wsDash.Cell(r, 1).Value = filasEstado[i].Item1;
                wsDash.Cell(r, 1).Style.Fill.SetBackgroundColor(XLColor.FromHtml(filasEstado[i].Item5))
                    .Font.SetFontColor(XLColor.FromHtml(filasEstado[i].Item6)).Font.SetBold();
                wsDash.Cell(r, 2).Value = filasEstado[i].Item2;
                wsDash.Cell(r, 2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                wsDash.Cell(r, 3).Value = filasEstado[i].Item3;
                wsDash.Cell(r, 3).Style.NumberFormat.Format = "0.0%";
                wsDash.Cell(r, 3).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Font.SetBold();
                wsDash.Cell(r, 4).Value = filasEstado[i].Item4;
            }

            wsDash.Cell(14, 1).Value = "TOTAL GENERAL";
            wsDash.Cell(14, 2).FormulaA1 = "=SUM(B11:B13)";
            wsDash.Cell(14, 3).FormulaA1 = "=SUM(C11:C13)";
            wsDash.Cell(14, 3).Style.NumberFormat.Format = "0.0%";
            wsDash.Cell(14, 4).Value = "Base consolidada";
            EstilizarFilaTotal(wsDash.Range(14, 1, 14, 4));
            AplicarBordesTabla(wsDash.Range(10, 1, 14, 4));

            // Tabla Destacados Clínicos (Filas 16 a 21, Cols A-D)
            wsDash.Cell(16, 1).Value = "INDICADORES CLÍNICOS DESTACADOS";
            wsDash.Range(16, 1, 16, 4).Merge().Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#0B4199")).Font.SetFontSize(11);

            wsDash.Cell(17, 1).Value = "Métrica";
            wsDash.Range(17, 2, 17, 3).Merge().Value = "Resultado Principal";
            wsDash.Cell(17, 4).Value = "Detalle";
            EstilizarCabeceraTabla(wsDash.Range(17, 1, 17, 4), "#114EA8");

            var destacados = new[]
            {
                ("Paciente Recurrente", topPaciente?.First().Paciente?.NombreCompleto ?? "Sin registros", $"{topPaciente?.Count() ?? 0} citas"),
                ("Médico Mayor Demanda", topMedico?.First().Medico?.NombreCompleto ?? "Sin registros", $"{topMedico?.Count() ?? 0} citas"),
                ("Especialidad Líder", topEspecialidad?.Key ?? "Sin registros", $"{topEspecialidad?.Count() ?? 0} citas"),
                ("Motivo Cancelación", topMotivo?.Key ?? "Sin cancelaciones", $"{topMotivo?.Count() ?? 0} casos")
            };

            for (int i = 0; i < destacados.Length; i++)
            {
                int r = 18 + i;
                wsDash.Cell(r, 1).Value = destacados[i].Item1;
                wsDash.Cell(r, 1).Style.Font.SetBold();
                wsDash.Range(r, 2, r, 3).Merge().Value = destacados[i].Item2;
                wsDash.Cell(r, 4).Value = destacados[i].Item3;
                if (r % 2 == 0) wsDash.Range(r, 1, r, 4).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F4F8FF"));
            }
            AplicarBordesTabla(wsDash.Range(17, 1, 21, 4));

            // Incrustar Gráfico 1: TORTA CON PORCENTAJES (Debajo de las tablas, Cols A-E)
            byte[] imgTorta = GenerarGraficoTortaEstados(totalActivas, totalRealizadas, totalCanceladas);
            using (var msTorta = new MemoryStream(imgTorta))
            {
                wsDash.AddPicture(msTorta)
                    .MoveTo(wsDash.Cell(23, 1))
                    .WithSize(430, 300);
            }

            // Incrustar Gráfico 2: BARRAS CON PORCENTAJES POR MÉDICO (A la derecha, Cols F-K)
            byte[] imgBarrasMedicos = GenerarGraficoBarrasCumplimiento(
                datosMedicos.Select(d => d.Nombre).ToArray(),
                datosMedicos.Select(d => d.Pct).ToArray()
            );
            using (var msBarras = new MemoryStream(imgBarrasMedicos))
            {
                wsDash.AddPicture(msBarras)
                    .MoveTo(wsDash.Cell(9, 6))
                    .WithSize(540, 460);
            }

            wsDash.Columns(1, 11).Width = 16;
            wsDash.Column(1).Width = 22;
            wsDash.Column(4).Width = 22;

            // =========================================================================
            // PESTAÑA 2: RENDIMIENTO DETALLADO POR MÉDICO (CON FÓRMULAS NATIVAS)
            // =========================================================================
            var wsMed = workbook.Worksheets.Add("Rendimiento_Medicos");
            wsMed.ShowGridLines = false;
            ConfigurarEncabezadoInstitucional(wsMed, "Rendimiento y Cumplimiento por Profesional Médico",
                "Evaluación individual de carga asistencial y tasa de efectividad", 7);

            string[] headersMed = { "Médico", "Especialidad", "Activas", "Realizadas", "Canceladas", "Total Gestionadas", "% Cumplimiento" };
            for (int i = 0; i < headersMed.Length; i++)
            {
                var cell = wsMed.Cell(5, i + 1);
                cell.Value = headersMed[i];
                EstilizarCabeceraTabla(cell, "#114EA8");
            }

            int filaMed = 6;
            foreach (var d in datosMedicos)
            {
                wsMed.Cell(filaMed, 1).Value = d.Nombre;
                wsMed.Cell(filaMed, 1).Style.Font.SetBold();
                wsMed.Cell(filaMed, 2).Value = d.Especialidad;
                wsMed.Cell(filaMed, 3).Value = d.Activas;
                wsMed.Cell(filaMed, 4).Value = d.Realizadas;
                wsMed.Cell(filaMed, 5).Value = d.Canceladas;
                wsMed.Cell(filaMed, 6).FormulaA1 = $"=SUM(C{filaMed}:E{filaMed})";
                wsMed.Cell(filaMed, 7).FormulaA1 = $"=IF((D{filaMed}+E{filaMed})>0, D{filaMed}/(D{filaMed}+E{filaMed}), 0)";
                wsMed.Cell(filaMed, 7).Style.NumberFormat.Format = "0.0%";
                wsMed.Cell(filaMed, 7).Style.Font.SetBold();

                wsMed.Range(filaMed, 3, filaMed, 7).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                if (filaMed % 2 == 0)
                    wsMed.Range(filaMed, 1, filaMed, 7).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F4F8FF"));

                filaMed++;
            }

            if (filaMed > 6)
            {
                wsMed.Cell(filaMed, 1).Value = "TOTAL CONSOLIDADO";
                wsMed.Cell(filaMed, 2).Value = $"{datosMedicos.Count} médicos";
                wsMed.Cell(filaMed, 3).FormulaA1 = $"=SUM(C6:C{filaMed - 1})";
                wsMed.Cell(filaMed, 4).FormulaA1 = $"=SUM(D6:D{filaMed - 1})";
                wsMed.Cell(filaMed, 5).FormulaA1 = $"=SUM(E6:E{filaMed - 1})";
                wsMed.Cell(filaMed, 6).FormulaA1 = $"=SUM(F6:F{filaMed - 1})";
                wsMed.Cell(filaMed, 7).FormulaA1 = $"=IF((D{filaMed}+E{filaMed})>0, D{filaMed}/(D{filaMed}+E{filaMed}), 0)";
                wsMed.Cell(filaMed, 7).Style.NumberFormat.Format = "0.0%";
                wsMed.Range(filaMed, 3, filaMed, 7).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                EstilizarFilaTotal(wsMed.Range(filaMed, 1, filaMed, 7));
                AplicarBordesTabla(wsMed.Range(5, 1, filaMed, 7));
            }
            wsMed.Columns().AdjustToContents();

            // =========================================================================
            // PESTAÑA 3: PROYECCIÓN TRIMESTRAL DE DEMANDA Y CUMPLIMIENTO
            // =========================================================================
            var wsProy = workbook.Worksheets.Add("Proyeccion_Trimestral");
            wsProy.ShowGridLines = false;
            ConfigurarEncabezadoInstitucional(wsProy, "Proyección Estadística de Demanda y Atención (Próximos 3 Meses)",
                "Modelo predictivo basado en volumen histórico, crecimiento estacional (+6% mensual) y escenario de mejora (+15% retención)", 7);

            double baseMensual = Math.Max(totalGeneral, 10);
            double tasaActual = totalCerradas > 0 ? (double)totalRealizadas / totalCerradas : 0.50;
            double tasaOptimizada = Math.Min(tasaActual + 0.15, 0.95);

            string[] headersProy = {
                "Periodo Proyectado", "Citas Agendadas Est.", "Realizadas (Tendencia Actual)",
                "Cancelaciones Est.", "% Cumplimiento Base", "Realizadas (Escenario Optimizado)", "% Cumplimiento Meta"
            };
            for (int i = 0; i < headersProy.Length; i++)
            {
                var cell = wsProy.Cell(5, i + 1);
                cell.Value = headersProy[i];
                EstilizarCabeceraTabla(cell, "#0B4199");
            }

            string[] nombresMeses = new string[3];
            double[] citasProyArr = new double[3];
            double[] realBaseArr = new double[3];
            double[] realOptArr = new double[3];

            for (int m = 1; m <= 3; m++)
            {
                int r = 5 + m;
                DateTime mesFuturo = DateTime.Now.AddMonths(m);
                string etiquetaMes = mesFuturo.ToString("MMMM yyyy").ToUpper();
                double factorCrecimiento = Math.Pow(1.06, m);
                int citasEst = (int)Math.Round(baseMensual * factorCrecimiento);

                nombresMeses[m - 1] = mesFuturo.ToString("MMM yyyy");
                citasProyArr[m - 1] = citasEst;
                realBaseArr[m - 1] = Math.Round(citasEst * tasaActual, 0);
                realOptArr[m - 1] = Math.Round(citasEst * tasaOptimizada, 0);

                wsProy.Cell(r, 1).Value = etiquetaMes;
                wsProy.Cell(r, 1).Style.Font.SetBold();
                wsProy.Cell(r, 2).Value = citasEst;
                wsProy.Cell(r, 3).FormulaA1 = $"=ROUND(B{r}*{tasaActual.ToString(System.Globalization.CultureInfo.InvariantCulture)},0)";
                wsProy.Cell(r, 4).FormulaA1 = $"=B{r}-C{r}";
                wsProy.Cell(r, 5).Value = tasaActual;
                wsProy.Cell(r, 5).Style.NumberFormat.Format = "0.0%";
                wsProy.Cell(r, 6).FormulaA1 = $"=ROUND(B{r}*{tasaOptimizada.ToString(System.Globalization.CultureInfo.InvariantCulture)},0)";
                wsProy.Cell(r, 7).Value = tasaOptimizada;
                wsProy.Cell(r, 7).Style.NumberFormat.Format = "0.0%";
                wsProy.Cell(r, 7).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DCFCE7"))
                    .Font.SetFontColor(XLColor.FromHtml("#15803D")).Font.SetBold();

                wsProy.Range(r, 2, r, 7).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            wsProy.Cell(9, 1).Value = "TOTAL TRIMESTRE";
            wsProy.Cell(9, 2).FormulaA1 = "=SUM(B6:B8)";
            wsProy.Cell(9, 3).FormulaA1 = "=SUM(C6:C8)";
            wsProy.Cell(9, 4).FormulaA1 = "=SUM(D6:D8)";
            wsProy.Cell(9, 5).FormulaA1 = "=C9/B9";
            wsProy.Cell(9, 5).Style.NumberFormat.Format = "0.0%";
            wsProy.Cell(9, 6).FormulaA1 = "=SUM(F6:F8)";
            wsProy.Cell(9, 7).FormulaA1 = "=F9/B9";
            wsProy.Cell(9, 7).Style.NumberFormat.Format = "0.0%";
            wsProy.Range(9, 2, 9, 7).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            EstilizarFilaTotal(wsProy.Range(9, 1, 9, 7));
            AplicarBordesTabla(wsProy.Range(5, 1, 9, 7));

            // Gráfico de Barras Agrupadas de Proyección Trimestral
            byte[] imgProy = GenerarGraficoProyeccionTrimestral(nombresMeses, citasProyArr, realBaseArr, realOptArr);
            using (var msProy = new MemoryStream(imgProy))
            {
                wsProy.AddPicture(msProy)
                    .MoveTo(wsProy.Cell(11, 1))
                    .WithSize(680, 320);
            }

            wsProy.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Reporte_Estadisticas_CitasMedicas_{DateTime.Now:yyyy-MM-dd}.xlsx"
            );
        }

        // =========================================================================
        // MÉTODOS AUXILIARES DE DISEÑO Y GRÁFICOS (SCOTTPLOT)
        // =========================================================================
        private static void ConfigurarEncabezadoInstitucional(IXLWorksheet ws, string titulo, string subtitulo, int maxCol)
        {
            ws.Row(1).Height = 28;
            ws.Row(2).Height = 20;
            var r1 = ws.Range(1, 1, 1, maxCol).Merge();
            r1.Value = $"  {titulo}";
            r1.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#0B4199"))
                .Font.SetFontColor(XLColor.White).Font.SetBold().Font.SetFontSize(14)
                .Alignment.SetVertical(XLAlignmentVerticalValues.Center);

            var r2 = ws.Range(2, 1, 2, maxCol).Merge();
            r2.Value = $"  {subtitulo}";
            r2.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#1565D8"))
                .Font.SetFontColor(XLColor.FromHtml("#E0F2FE")).Font.SetItalic().Font.SetFontSize(9.5)
                .Alignment.SetVertical(XLAlignmentVerticalValues.Center);

            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
        }

        private static void CrearTarjetaKpi(IXLWorksheet ws, int filaInicio, int colIni, int colFin, string etiqueta, string valor, string detalle, string hexBorde, string hexFondo)
        {
            var rTop = ws.Range(filaInicio, colIni, filaInicio, colFin).Merge();
            rTop.Value = etiqueta;
            rTop.Style.Fill.SetBackgroundColor(XLColor.FromHtml(hexFondo))
                .Font.SetFontColor(XLColor.FromHtml(hexBorde)).Font.SetBold().Font.SetFontSize(8.5)
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            rTop.Style.Border.SetTopBorder(XLBorderStyleValues.Thick).Border.SetTopBorderColor(XLColor.FromHtml(hexBorde));

            var rVal = ws.Range(filaInicio + 1, colIni, filaInicio + 1, colFin).Merge();
            rVal.Value = valor;
            rVal.Style.Fill.SetBackgroundColor(XLColor.FromHtml(hexFondo))
                .Font.SetFontColor(XLColor.FromHtml("#0F172A")).Font.SetBold().Font.SetFontSize(16)
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            var rDet = ws.Range(filaInicio + 2, colIni, filaInicio + 2, colFin).Merge();
            rDet.Value = detalle;
            rDet.Style.Fill.SetBackgroundColor(XLColor.FromHtml(hexFondo))
                .Font.SetFontColor(XLColor.FromHtml("#475569")).Font.SetFontSize(8.5)
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        }

        private static void EstilizarCabeceraTabla(IXLCell cell, string hexBg)
        {
            cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Font.SetFontSize(10);
            cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml(hexBg));
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.WrapText = true;
        }

        private static void EstilizarCabeceraTabla(IXLRange range, string hexBg)
        {
            range.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Font.SetFontSize(10);
            range.Style.Fill.SetBackgroundColor(XLColor.FromHtml(hexBg));
            range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }

        private static void EstilizarFilaTotal(IXLRange range)
        {
            range.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#0B4199"));
            range.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));
        }

        private static void AplicarBordesTabla(IXLRange range)
        {
            range.Style.Border.SetOutsideBorder(XLBorderStyleValues.Medium).Border.SetOutsideBorderColor(XLColor.FromHtml("#94A3B8"));
            range.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(XLColor.FromHtml("#CBD5E1"));
        }

        private static byte[] GenerarGraficoTortaEstados(int activas, int realizadas, int canceladas)
        {
            var plt = new Plot();
            plt.Title("Distribución Porcentual de Citas", size: 14);
            double total = Math.Max(activas + realizadas + canceladas, 1);

            var slices = new List<PieSlice>
            {
                new PieSlice { Value = activas, FillColor = Color.FromHex("#22C55E"), Label = $"Activas\n({activas / total:P1})" },
                new PieSlice { Value = realizadas, FillColor = Color.FromHex("#1D70F5"), Label = $"Realizadas\n({realizadas / total:P1})" },
                new PieSlice { Value = canceladas, FillColor = Color.FromHex("#EF4444"), Label = $"Canceladas\n({canceladas / total:P1})" }
            };

            var pie = plt.Add.Pie(slices);
            pie.ExplodeFraction = 0.05;
            pie.SliceLabelDistance = 0.65;
            plt.Axes.Frameless();
            plt.HideGrid();

            return plt.GetImageBytes(480, 340, ImageFormat.Png);
        }

        private static byte[] GenerarGraficoBarrasCumplimiento(string[] medicos, double[] porcentajes)
        {
            var plt = new Plot();
            plt.Title("Porcentaje de Cumplimiento por Médico (%)", size: 14);

            if (medicos.Length > 0)
            {
                var bars = new List<Bar>();
                var ticks = new List<Tick>();

                for (int i = 0; i < medicos.Length; i++)
                {
                    bars.Add(new Bar
                    {
                        Position = i,
                        Value = porcentajes[i],
                        FillColor = porcentajes[i] >= 50 ? Color.FromHex("#1565D8") : Color.FromHex("#F59E0B"),
                        Label = $"{porcentajes[i]:0.0}%"
                    });
                    ticks.Add(new Tick(i, medicos[i]));
                }

                var barPlot = plt.Add.Bars(bars);
                barPlot.Horizontal = true;
                barPlot.ValueLabelStyle.Bold = true;
                barPlot.ValueLabelStyle.FontSize = 10;

                plt.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericManual(ticks.ToArray());
                plt.Axes.SetLimitsX(0, 115);
            }

            return plt.GetImageBytes(600, 500, ImageFormat.Png);
        }

        private static byte[] GenerarGraficoProyeccionTrimestral(string[] meses, double[] agendadas, double[] baseReal, double[] optReal)
        {
            var plt = new Plot();
            plt.Title("Proyección Trimestral: Agendadas vs. Realizadas (Base y Optimizada)", size: 14);

            var ticks = new List<Tick>();
            for (int i = 0; i < meses.Length; i++)
            {
                double x = i * 4;
                var b1 = plt.Add.Bar(position: x, value: agendadas[i]);
                b1.Color = Color.FromHex("#0B4199");

                var b2 = plt.Add.Bar(position: x + 1, value: baseReal[i]);
                b2.Color = Color.FromHex("#3B9EFF");

                var b3 = plt.Add.Bar(position: x + 2, value: optReal[i]);
                b3.Color = Color.FromHex("#10B981");

                ticks.Add(new Tick(x + 1, meses[i]));
            }

            plt.Legend.IsVisible = true;
            plt.Legend.ManualItems.Add(new LegendItem { LabelText = "Citas Agendadas Est.", FillColor = Color.FromHex("#0B4199") });
            plt.Legend.ManualItems.Add(new LegendItem { LabelText = "Realizadas (Tendencia Actual)", FillColor = Color.FromHex("#3B9EFF") });
            plt.Legend.ManualItems.Add(new LegendItem { LabelText = "Realizadas (Meta +15%)", FillColor = Color.FromHex("#10B981") });

            plt.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(ticks.ToArray());
            plt.Axes.Margins(bottom: 0, top: 0.18);

            return plt.GetImageBytes(760, 360, ImageFormat.Png);
        }
    }
}