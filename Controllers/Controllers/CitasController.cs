using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;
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

            // Filtrado automático según rol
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

        [HttpPost]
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
            if (cita != null && cita.Estado == EstadoCita.Activa)
            {
                cita.FechaHora = FechaHora;
                if (!string.IsNullOrWhiteSpace(Motivo))
                    cita.Motivo = Motivo.Trim();

                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { filtro = "Activas" });
        }

        [HttpPost]
        public async Task<IActionResult> MarcarRealizada(int id)
        {
            var cita = await _context.Citas.FindAsync(id);
            if (cita != null && cita.Estado == EstadoCita.Activa)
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
            if (cita != null && cita.Estado == EstadoCita.Activa)
            {
                string motivo = string.IsNullOrWhiteSpace(motivoCancelacion)
                    ? "Cancelada por el usuario"
                    : motivoCancelacion.Trim();

                await _context.Database.ExecuteSqlRawAsync(
                    "CALL sp_CancelarCita({0}, {1})", id, motivo);
            }
            return RedirectToAction(nameof(Index), new { filtro = "Canceladas" });
        }

        // Exportar a Excel con ClosedXML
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

            // HOJA 1: LISTADO DE CITAS
            var ws = workbook.Worksheets.Add($"Citas_{filtro}");
            ws.Cell(1, 1).Value = $"CitasMedicas - Reporte de Citas ({filtro})";
            ws.Range(1, 1, 1, 7).Merge().Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(XLColor.FromHtml("#0b4199"));
            ws.Cell(2, 1).Value = $"Generado el {DateTime.Now:dd/MM/yyyy HH:mm} por {User.Identity?.Name ?? "Usuario"}";
            ws.Range(2, 1, 2, 7).Merge().Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray);

            string[] headers = { "ID", "Estado", "Paciente", "Médico", "Especialidad", "Fecha y Hora", "Motivo / Detalle" };
            for (int i = 0; i < headers.Length; i++)
            {
                var cell = ws.Cell(4, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White);
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#0b4199"));
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            int fila = 5;
            foreach (var c in citas)
            {
                ws.Cell(fila, 1).Value = c.Id;
                ws.Cell(fila, 2).Value = c.Estado.ToString();
                ws.Cell(fila, 3).Value = c.Paciente?.NombreCompleto ?? "";
                ws.Cell(fila, 4).Value = c.Medico?.NombreCompleto ?? "";
                ws.Cell(fila, 5).Value = c.Medico?.Especialidad ?? "";
                ws.Cell(fila, 6).Value = c.FechaHora.ToString("dd/MM/yyyy HH:mm");
                ws.Cell(fila, 7).Value = c.Estado == EstadoCita.Cancelada
                    ? $"Cancelada: {c.MotivoCancelacion} (Original: {c.Motivo})"
                    : c.Motivo;

                if (fila % 2 == 0)
                    ws.Range(fila, 1, fila, 7).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#f8fafc"));

                fila++;
            }

            ws.Range(4, 1, Math.Max(4, fila - 1), 7).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            ws.Range(4, 1, Math.Max(4, fila - 1), 7).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin);
            ws.Columns().AdjustToContents();

            // HOJA 2: HISTORIAL DE MOVIMIENTOS (Solo Admin)
            if (User.IsInRole("Admin"))
            {
                var historial = await _context.Historial
                    .Include(h => h.Cita).ThenInclude(c => c!.Paciente)
                    .OrderByDescending(h => h.FechaRegistro)
                    .ToListAsync();

                var wsHist = workbook.Worksheets.Add("Historial_Movimientos");
                string[] histHeaders = { "Cita ID", "Paciente", "Acción", "Detalle", "Fecha Registro" };
                for (int i = 0; i < histHeaders.Length; i++)
                {
                    var cell = wsHist.Cell(1, i + 1);
                    cell.Value = histHeaders[i];
                    cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White);
                    cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#1d70f5"));
                }

                int fHist = 2;
                foreach (var h in historial)
                {
                    wsHist.Cell(fHist, 1).Value = h.CitaId;
                    wsHist.Cell(fHist, 2).Value = h.Cita?.Paciente?.NombreCompleto ?? "";
                    wsHist.Cell(fHist, 3).Value = h.Accion;
                    wsHist.Cell(fHist, 4).Value = h.Detalle;
                    wsHist.Cell(fHist, 5).Value = h.FechaRegistro.ToString("dd/MM/yyyy HH:mm");
                    fHist++;
                }
                wsHist.Columns().AdjustToContents();
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            var content = stream.ToArray();

            return File(
                content,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Reporte_Citas_{filtro}_{DateTime.Now:yyyy-MM-dd}.xlsx"
            );
        }
    }
}