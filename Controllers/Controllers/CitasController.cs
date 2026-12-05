using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;
using ScottPlot;
using CitasMedicas.Data;
using CitasMedicas.Models;

namespace CitasMedicas.Controllers
{
    [Authorize]
    public class CitasController : Controller
    {
        private readonly ApplicationDbContext _context;

        public CitasController(ApplicationDbContext context)
        {
            _context = context;
        }

        // Vista unificada con filtro: Activas, Realizadas, Canceladas, Todas
        public async Task<IActionResult> Index(string filtro = "Activas")
        {
            var query = _context.Citas
                .Include(c => c.Paciente)
                .Include(c => c.Medico)
                .AsQueryable();

            // Filtrado automático según rol (Admin ve todo; Médico y Paciente filtran por su ID)
            if (User.IsInRole("Medico") && int.TryParse(User.FindFirst("MedicoId")?.Value, out int medicoId))
            {
                query = query.Where(c => c.MedicoId == medicoId);
            }
            else if (User.IsInRole("Paciente") && int.TryParse(User.FindFirst("PacienteId")?.Value, out int pacienteId))
            {
                query = query.Where(c => c.PacienteId == pacienteId);
            }

            // Filtrado por estado solicitado
            if (filtro == "Activas")
                query = query.Where(c => c.Estado == EstadoCita.Activa).OrderBy(c => c.FechaHora);
            else if (filtro == "Realizadas")
                query = query.Where(c => c.Estado == EstadoCita.Realizada).OrderByDescending(c => c.FechaHora);
            else if (filtro == "Canceladas")
                query = query.Where(c => c.Estado == EstadoCita.Cancelada).OrderByDescending(c => c.FechaCancelacion);
            else
                query = query.OrderByDescending(c => c.FechaHora);

            ViewBag.FiltroActual = filtro;

            var pacientes = await _context.Pacientes
                .Select(p => new { p.Id, Texto = p.Nombres + " " + p.Apellidos + " (CI: " + p.CI + ")" })
                .ToListAsync();

            var medicos = await _context.Medicos
                .Select(m => new { m.Id, Texto = m.Nombres + " " + m.Apellidos + " - " + m.Especialidad })
                .ToListAsync();

            ViewBag.Pacientes = new SelectList(pacientes, "Id", "Texto");
            ViewBag.Medicos = new SelectList(medicos, "Id", "Texto");

            if (User.IsInRole("Admin"))
            {
                ViewBag.Historial = await _context.Historial
                    .Include(h => h.Cita).ThenInclude(c => c!.Paciente)
                    .OrderByDescending(h => h.FechaRegistro)
                    .ToListAsync();
            }

            return View("~/Views/Home/Citas.cshtml", await query.ToListAsync());
        }

        // Agendar Nuevas Citas: Permitido para Admin y Paciente (Médico bloqueado)
        [HttpPost]
        [Authorize(Roles = "Admin,Paciente")]
        public async Task<IActionResult> Create(int PacienteId, int MedicoId, DateTime FechaHora, string Motivo)
        {
            if (User.IsInRole("Paciente") && int.TryParse(User.FindFirst("PacienteId")?.Value, out int pId))
                PacienteId = pId;

            if (PacienteId > 0 && MedicoId > 0 && !string.IsNullOrWhiteSpace(Motivo))
            {
                var nuevaCita = new Cita
                {
                    PacienteId = PacienteId,
                    MedicoId = MedicoId,
                    FechaHora = FechaHora,
                    Motivo = Motivo.Trim(),
                    Estado = EstadoCita.Activa
                };

                _context.Citas.Add(nuevaCita);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { filtro = "Activas" });
        }

        [HttpPost]
        public async Task<IActionResult> Edit(int id, DateTime FechaHora, string? Motivo)
        {
            var cita = await _context.Citas.FindAsync(id);
            if (cita != null && cita.Estado == EstadoCita.Activa && TieneAccesoACita(cita))
            {
                cita.FechaHora = FechaHora;
                if (!string.IsNullOrWhiteSpace(Motivo))
                    cita.Motivo = Motivo.Trim();

                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { filtro = "Activas" });
        }

        // Marcar Cita como Realizada: Permitido para Admin y Médico (Paciente bloqueado)
        [HttpPost]
        [Authorize(Roles = "Admin,Medico")]
        public async Task<IActionResult> MarcarRealizada(int id)
        {
            var cita = await _context.Citas.FindAsync(id);
            if (cita != null && cita.Estado == EstadoCita.Activa && TieneAccesoACita(cita))
            {
                cita.Estado = EstadoCita.Realizada;
                await _context.SaveChangesAsync();

                // Respaldo: asegura el registro en Historial si el trigger no lo insertó
                bool yaRegistrado = await _context.Historial
                    .AnyAsync(h => h.CitaId == id && h.Accion == "Realizada");

                if (!yaRegistrado)
                {
                    _context.Historial.Add(new Historial
                    {
                        CitaId = cita.Id,
                        Accion = "Realizada",
                        Detalle = $"Cita realizada: {cita.Motivo}",
                        FechaRegistro = DateTime.Now
                    });
                    await _context.SaveChangesAsync();
                }
            }
            return RedirectToAction(nameof(Index), new { filtro = "Realizadas" });
        }

        [HttpPost]
        public async Task<IActionResult> Cancelar(int id, string motivoCancelacion)
        {
            var cita = await _context.Citas.FindAsync(id);
            if (cita != null && cita.Estado == EstadoCita.Activa && TieneAccesoACita(cita))
            {
                string motivo = string.IsNullOrWhiteSpace(motivoCancelacion)
                    ? "Cancelada por el usuario"
                    : motivoCancelacion.Trim();

                await _context.Database.ExecuteSqlRawAsync(
                    "CALL sp_CancelarCita({0}, {1})", id, motivo);
            }
            return RedirectToAction(nameof(Index), new { filtro = "Canceladas" });
        }

        // Exportar a Excel con Diseño Ejecutivo + Proyección Operativa
        [HttpGet]
        public async Task<IActionResult> ExportarExcel(string filtro = "Activas")
        {
            var query = _context.Citas
                .Include(c => c.Paciente)
                .Include(c => c.Medico)
                .AsQueryable();

            if (User.IsInRole("Medico") && int.TryParse(User.FindFirst("MedicoId")?.Value, out int medicoId))
                query = query.Where(c => c.MedicoId == medicoId);
            else if (User.IsInRole("Paciente") && int.TryParse(User.FindFirst("PacienteId")?.Value, out int pacienteId))
                query = query.Where(c => c.PacienteId == pacienteId);

            if (filtro == "Activas")
                query = query.Where(c => c.Estado == EstadoCita.Activa).OrderBy(c => c.FechaHora);
            else if (filtro == "Realizadas")
                query = query.Where(c => c.Estado == EstadoCita.Realizada).OrderByDescending(c => c.FechaHora);
            else if (filtro == "Canceladas")
                query = query.Where(c => c.Estado == EstadoCita.Cancelada).OrderByDescending(c => c.FechaCancelacion);
            else
                query = query.OrderByDescending(c => c.FechaHora);

            var citas = await query.ToListAsync();

            using var workbook = new XLWorkbook();

            // =========================================================================
            // HOJA 1: LISTADO OPERATIVO DE CITAS
            // =========================================================================
            var ws = workbook.Worksheets.Add($"Citas_{filtro}");
            ws.ShowGridLines = false;
            ws.Row(1).Height = 28;
            ws.Row(2).Height = 20;

            var r1 = ws.Range(1, 1, 1, 7).Merge();
            r1.Value = $"  CitasMedicas - Reporte Operativo de Citas ({filtro})";
            r1.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#0B4199"))
                .Font.SetFontColor(XLColor.White).Font.SetBold().Font.SetFontSize(14);
            r1.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            var r2 = ws.Range(2, 1, 2, 7).Merge();
            r2.Value = $"  Generado el {DateTime.Now:dd/MM/yyyy HH:mm} por {User.Identity?.Name ?? "Usuario"} | Total registros: {citas.Count}";
            r2.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#1565D8"))
                .Font.SetFontColor(XLColor.FromHtml("#E0F2FE")).Font.SetItalic().Font.SetFontSize(9.5);
            r2.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            string[] headers = { "ID", "Estado", "Paciente", "Médico", "Especialidad", "Fecha y Hora", "Motivo / Detalle" };
            for (int i = 0; i < headers.Length; i++)
            {
                var cell = ws.Cell(4, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Font.SetFontSize(10);
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#114EA8"));
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }

            int fila = 5;
            foreach (var c in citas)
            {
                ws.Cell(fila, 1).Value = c.Id;
                ws.Cell(fila, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(fila, 1).Style.Font.SetBold();

                var cellEstado = ws.Cell(fila, 2);
                cellEstado.Value = c.Estado.ToString();
                cellEstado.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cellEstado.Style.Font.SetBold();

                if (c.Estado == EstadoCita.Activa)
                    cellEstado.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DCFCE7")).Font.SetFontColor(XLColor.FromHtml("#15803D"));
                else if (c.Estado == EstadoCita.Realizada)
                    cellEstado.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE")).Font.SetFontColor(XLColor.FromHtml("#1D4ED8"));
                else
                    cellEstado.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FEE2E2")).Font.SetFontColor(XLColor.FromHtml("#B91C1C"));

                ws.Cell(fila, 3).Value = c.Paciente?.NombreCompleto ?? "";
                ws.Cell(fila, 4).Value = c.Medico?.NombreCompleto ?? "";
                ws.Cell(fila, 5).Value = c.Medico?.Especialidad ?? "";
                ws.Cell(fila, 6).Value = c.FechaHora;
                ws.Cell(fila, 6).Style.NumberFormat.Format = "dd/mm/yyyy hh:mm";
                ws.Cell(fila, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(fila, 7).Value = c.Estado == EstadoCita.Cancelada
                    ? $"Cancelada: {c.MotivoCancelacion} (Original: {c.Motivo})"
                    : c.Motivo;

                if (fila % 2 == 0)
                {
                    ws.Range(fila, 1, fila, 1).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F4F8FF"));
                    ws.Range(fila, 3, fila, 7).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F4F8FF"));
                }

                fila++;
            }

            if (fila > 5)
            {
                ws.Cell(fila, 1).Value = "TOTAL";
                ws.Cell(fila, 2).FormulaA1 = $"=COUNTA(A5:A{fila - 1})";
                ws.Cell(fila, 3).Value = "citas incluidas en este reporte";
                ws.Range(fila, 1, fila, 7).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#0B4199"));
                ws.Range(fila, 1, fila, 7).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));
                ws.Range(4, 1, fila, 7).Style.Border.SetOutsideBorder(XLBorderStyleValues.Medium).Border.SetOutsideBorderColor(XLColor.FromHtml("#94A3B8"));
                ws.Range(4, 1, fila, 7).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(XLColor.FromHtml("#CBD5E1"));
            }

            ws.SheetView.FreezeRows(4);
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
            ws.Columns().AdjustToContents();

            // =========================================================================
            // HOJA 2: PROYECCIÓN OPERATIVA POR ESPECIALIDAD Y CARGA HORARIA
            // =========================================================================
            var wsProy = workbook.Worksheets.Add("Proyeccion_Operativa");
            wsProy.ShowGridLines = false;
            wsProy.Row(1).Height = 28;
            wsProy.Row(2).Height = 20;

            var p1 = wsProy.Range(1, 1, 1, 6).Merge();
            p1.Value = "  Proyección Operativa de Capacidad y Demanda por Especialidad";
            p1.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#0B4199"))
                .Font.SetFontColor(XLColor.White).Font.SetBold().Font.SetFontSize(14);
            p1.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            var p2 = wsProy.Range(2, 1, 2, 6).Merge();
            p2.Value = "  Estimación basada en 30 min por consulta y proyección de demanda próxima (+10% crecimiento operativo)";
            p2.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#1565D8"))
                .Font.SetFontColor(XLColor.FromHtml("#E0F2FE")).Font.SetItalic().Font.SetFontSize(9.5);
            p2.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            string[] headersProy = { "Especialidad", "Citas Actuales", "% Participación", "Horas Médicas Est.", "Proyección Próx. Mes", "Horas Proyectadas" };
            for (int i = 0; i < headersProy.Length; i++)
            {
                var cell = wsProy.Cell(4, i + 1);
                cell.Value = headersProy[i];
                cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Font.SetFontSize(10);
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#114EA8"));
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }

            var porEspecialidad = citas
                .GroupBy(c => c.Medico?.Especialidad ?? "General")
                .Select(g => new { Especialidad = g.Key, Cantidad = g.Count() })
                .OrderByDescending(x => x.Cantidad)
                .ToList();

            int fProy = 5;
            int totalCitasVista = Math.Max(citas.Count, 1);
            foreach (var item in porEspecialidad)
            {
                wsProy.Cell(fProy, 1).Value = item.Especialidad;
                wsProy.Cell(fProy, 1).Style.Font.SetBold();
                wsProy.Cell(fProy, 2).Value = item.Cantidad;
                wsProy.Cell(fProy, 3).Value = (double)item.Cantidad / totalCitasVista;
                wsProy.Cell(fProy, 3).Style.NumberFormat.Format = "0.0%";
                wsProy.Cell(fProy, 4).FormulaA1 = $"=B{fProy}*0.5";
                wsProy.Cell(fProy, 4).Style.NumberFormat.Format = "0.0\" hrs\"";
                wsProy.Cell(fProy, 5).FormulaA1 = $"=ROUNDUP(B{fProy}*1.10,0)";
                wsProy.Cell(fProy, 6).FormulaA1 = $"=E{fProy}*0.5";
                wsProy.Cell(fProy, 6).Style.NumberFormat.Format = "0.0\" hrs\"";

                wsProy.Range(fProy, 2, fProy, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                if (fProy % 2 == 0)
                    wsProy.Range(fProy, 1, fProy, 6).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F4F8FF"));

                fProy++;
            }

            if (fProy > 5)
            {
                wsProy.Cell(fProy, 1).Value = "TOTAL OPERATIVO";
                wsProy.Cell(fProy, 2).FormulaA1 = $"=SUM(B5:B{fProy - 1})";
                wsProy.Cell(fProy, 3).FormulaA1 = $"=SUM(C5:C{fProy - 1})";
                wsProy.Cell(fProy, 3).Style.NumberFormat.Format = "0.0%";
                wsProy.Cell(fProy, 4).FormulaA1 = $"=SUM(D5:D{fProy - 1})";
                wsProy.Cell(fProy, 4).Style.NumberFormat.Format = "0.0\" hrs\"";
                wsProy.Cell(fProy, 5).FormulaA1 = $"=SUM(E5:E{fProy - 1})";
                wsProy.Cell(fProy, 6).FormulaA1 = $"=SUM(F5:F{fProy - 1})";
                wsProy.Cell(fProy, 6).Style.NumberFormat.Format = "0.0\" hrs\"";

                wsProy.Range(fProy, 2, fProy, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                wsProy.Range(fProy, 1, fProy, 6).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#0B4199"));
                wsProy.Range(fProy, 1, fProy, 6).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));
                wsProy.Range(4, 1, fProy, 6).Style.Border.SetOutsideBorder(XLBorderStyleValues.Medium).Border.SetOutsideBorderColor(XLColor.FromHtml("#94A3B8"));
                wsProy.Range(4, 1, fProy, 6).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(XLColor.FromHtml("#CBD5E1"));

                // Gráfico de Barras de Participación Porcentual por Especialidad
                var pltEsp = new Plot();
                pltEsp.Title("Participación Porcentual por Especialidad (%)", size: 13);
                var bars = new List<Bar>();
                var ticks = new List<Tick>();
                for (int i = 0; i < porEspecialidad.Count; i++)
                {
                    double pct = Math.Round((double)porEspecialidad[i].Cantidad / totalCitasVista * 100, 1);
                    bars.Add(new Bar
                    {
                        Position = i,
                        Value = pct,
                        FillColor = Color.FromHex("#1565D8"),
                        Label = $"{pct:0.0}%"
                    });
                    ticks.Add(new Tick(i, porEspecialidad[i].Especialidad));
                }
                var bp = pltEsp.Add.Bars(bars);
                bp.Horizontal = true;
                bp.ValueLabelStyle.Bold = true;
                pltEsp.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericManual(ticks.ToArray());
                pltEsp.Axes.SetLimitsX(0, 100);

                using var msEsp = new MemoryStream(pltEsp.GetImageBytes(620, 360, ImageFormat.Png));
                wsProy.AddPicture(msEsp).MoveTo(wsProy.Cell(fProy + 2, 1)).WithSize(560, 320);
            }

            wsProy.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            wsProy.PageSetup.FitToPages(1, 0);
            wsProy.Columns().AdjustToContents();

            // =========================================================================
            // HOJA 3: HISTORIAL DE MOVIMIENTOS (Solo Admin)
            // =========================================================================
            if (User.IsInRole("Admin"))
            {
                var historial = await _context.Historial
                    .Include(h => h.Cita).ThenInclude(c => c!.Paciente)
                    .OrderByDescending(h => h.FechaRegistro)
                    .ToListAsync();

                var wsHist = workbook.Worksheets.Add("Historial_Movimientos");
                wsHist.ShowGridLines = false;
                wsHist.Row(1).Height = 28;
                var h1 = wsHist.Range(1, 1, 1, 5).Merge();
                h1.Value = "  Bitácora de Auditoría y Movimientos del Sistema";
                h1.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#0B4199"))
                    .Font.SetFontColor(XLColor.White).Font.SetBold().Font.SetFontSize(13);
                h1.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                string[] histHeaders = { "Cita ID", "Paciente", "Acción", "Detalle", "Fecha Registro" };
                for (int i = 0; i < histHeaders.Length; i++)
                {
                    var cell = wsHist.Cell(3, i + 1);
                    cell.Value = histHeaders[i];
                    cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White);
                    cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#114EA8"));
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }

                int fHist = 4;
                foreach (var h in historial)
                {
                    wsHist.Cell(fHist, 1).Value = h.CitaId;
                    wsHist.Cell(fHist, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    wsHist.Cell(fHist, 1).Style.Font.SetBold();
                    wsHist.Cell(fHist, 2).Value = h.Cita?.Paciente?.NombreCompleto ?? "";

                    var cAccion = wsHist.Cell(fHist, 3);
                    cAccion.Value = h.Accion;
                    cAccion.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    cAccion.Style.Font.SetBold();
                    if (h.Accion.Contains("Cancelada", StringComparison.OrdinalIgnoreCase))
                        cAccion.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#FEE2E2")).Font.SetFontColor(XLColor.FromHtml("#B91C1C"));
                    else if (h.Accion.Contains("Realizada", StringComparison.OrdinalIgnoreCase))
                        cAccion.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE")).Font.SetFontColor(XLColor.FromHtml("#1D4ED8"));
                    else
                        cAccion.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#DCFCE7")).Font.SetFontColor(XLColor.FromHtml("#15803D"));

                    wsHist.Cell(fHist, 4).Value = h.Detalle;
                    wsHist.Cell(fHist, 5).Value = h.FechaRegistro;
                    wsHist.Cell(fHist, 5).Style.NumberFormat.Format = "dd/mm/yyyy hh:mm";
                    wsHist.Cell(fHist, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    if (fHist % 2 == 0)
                    {
                        wsHist.Range(fHist, 1, fHist, 2).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F4F8FF"));
                        wsHist.Range(fHist, 4, fHist, 5).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F4F8FF"));
                    }
                    fHist++;
                }

                if (fHist > 4)
                {
                    wsHist.Range(3, 1, fHist - 1, 5).Style.Border.SetOutsideBorder(XLBorderStyleValues.Medium).Border.SetOutsideBorderColor(XLColor.FromHtml("#94A3B8"));
                    wsHist.Range(3, 1, fHist - 1, 5).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(XLColor.FromHtml("#CBD5E1"));
                }

                wsHist.SheetView.FreezeRows(3);
                wsHist.Columns().AdjustToContents();
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Reporte_Citas_{filtro}_{DateTime.Now:yyyy-MM-dd}.xlsx"
            );
        }

        // Verifica que el usuario autenticado sea dueño de la cita (o Admin)
        private bool TieneAccesoACita(Cita cita)
        {
            if (User.IsInRole("Admin"))
                return true;

            if (User.IsInRole("Medico") && int.TryParse(User.FindFirst("MedicoId")?.Value, out int medicoId))
                return cita.MedicoId == medicoId;

            if (User.IsInRole("Paciente") && int.TryParse(User.FindFirst("PacienteId")?.Value, out int pacienteId))
                return cita.PacienteId == pacienteId;

            return false;
        }
    }
}