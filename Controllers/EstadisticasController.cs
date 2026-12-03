using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;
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

            // 1. Paciente más recurrente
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

            // 2. Médico con mayor demanda (Activas + Realizadas)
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

            // 3. Especialidad más solicitada
            var topEspecialidad = todasLasCitas
                .Where(c => c.Medico != null && c.Estado != EstadoCita.Cancelada)
                .GroupBy(c => c.Medico!.Especialidad)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            ViewBag.EspecialidadTop = topEspecialidad?.Key ?? "Sin registros";
            ViewBag.EspecialidadCantidad = topEspecialidad?.Count() ?? 0;

            // 4. Tasas por estado y Tasa de Cumplimiento Efectivo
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

            // 5. Motivo principal de cancelación
            var topMotivo = citasCanceladas
                .Where(c => !string.IsNullOrEmpty(c.MotivoCancelacion))
                .GroupBy(c => c.MotivoCancelacion)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            ViewBag.MotivoCancelacionTop = topMotivo?.Key ?? "Sin cancelaciones";
            ViewBag.MotivoCancelacionCantidad = topMotivo?.Count() ?? 0;

            // Tabla resumen por médico con cumplimiento individual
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

        // Exportar Estadísticas a Excel con ClosedXML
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

            var topPaciente = todasLasCitas
                .GroupBy(c => c.PacienteId)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            var topMedico = todasLasCitas
                .Where(c => c.Estado != EstadoCita.Cancelada)
                .GroupBy(c => c.MedicoId)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            var topEspecialidad = todasLasCitas
                .Where(c => c.Medico != null && c.Estado != EstadoCita.Cancelada)
                .GroupBy(c => c.Medico!.Especialidad)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            var topMotivo = citasCanceladas
                .Where(c => !string.IsNullOrEmpty(c.MotivoCancelacion))
                .GroupBy(c => c.MotivoCancelacion)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            int totalActivas = citasActivas.Count;
            int totalRealizadas = citasRealizadas.Count;
            int totalCanceladas = citasCanceladas.Count;
            int totalGeneral = todasLasCitas.Count;
            int totalCerradas = totalRealizadas + totalCanceladas;

            double pctActivas = totalGeneral > 0 ? Math.Round((double)totalActivas / totalGeneral * 100, 1) : 0;
            double pctRealizadas = totalGeneral > 0 ? Math.Round((double)totalRealizadas / totalGeneral * 100, 1) : 0;
            double pctCanceladas = totalGeneral > 0 ? Math.Round((double)totalCanceladas / totalGeneral * 100, 1) : 0;
            double tasaCumplimiento = totalCerradas > 0 ? Math.Round((double)totalRealizadas / totalCerradas * 100, 1) : 0;

            using var workbook = new XLWorkbook();

            // HOJA 1: RESUMEN DE INDICADORES
            var wsResumen = workbook.Worksheets.Add("Resumen_General");
            wsResumen.Cell(1, 1).Value = "CitasMedicas - Reporte Estadístico General";
            wsResumen.Range(1, 1, 1, 3).Merge().Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(XLColor.FromHtml("#0b4199"));
            wsResumen.Cell(2, 1).Value = $"Generado el {DateTime.Now:dd/MM/yyyy HH:mm} por {User.Identity?.Name ?? "Usuario"}";
            wsResumen.Range(2, 1, 2, 3).Merge().Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray);

            string[] headersRes = { "Indicador", "Resultado Principal", "Detalle / Métrica" };
            for (int i = 0; i < headersRes.Length; i++)
            {
                var cell = wsResumen.Cell(4, i + 1);
                cell.Value = headersRes[i];
                cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White);
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#0b4199"));
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            var indicadores = new List<(string Ind, string Val, string Det)>
            {
                ("Total de Citas Registradas", totalGeneral.ToString(), "100% del historial"),
                ("Citas Activas", totalActivas.ToString(), $"{pctActivas}% del total"),
                ("Citas Realizadas", totalRealizadas.ToString(), $"{pctRealizadas}% del total"),
                ("Citas Canceladas", totalCanceladas.ToString(), $"{pctCanceladas}% del total"),
                ("Tasa de Cumplimiento Efectivo", $"{tasaCumplimiento}%", $"{totalRealizadas} realizadas de {totalCerradas} cerradas"),
                ("Paciente Más Recurrente", topPaciente?.First().Paciente?.NombreCompleto ?? "Sin registros", $"{topPaciente?.Count() ?? 0} citas"),
                ("Médico con Mayor Demanda", topMedico?.First().Medico?.NombreCompleto ?? "Sin registros", $"{topMedico?.First().Medico?.Especialidad ?? "-"} ({topMedico?.Count() ?? 0} citas)"),
                ("Especialidad Más Solicitada", topEspecialidad?.Key ?? "Sin registros", $"{topEspecialidad?.Count() ?? 0} citas gestionadas"),
                ("Motivo Principal de Cancelación", topMotivo?.Key ?? "Sin cancelaciones", $"{topMotivo?.Count() ?? 0} repeticiones")
            };

            int filaRes = 5;
            foreach (var item in indicadores)
            {
                wsResumen.Cell(filaRes, 1).Value = item.Ind;
                wsResumen.Cell(filaRes, 1).Style.Font.SetBold();
                wsResumen.Cell(filaRes, 2).Value = item.Val;
                wsResumen.Cell(filaRes, 3).Value = item.Det;

                if (filaRes % 2 == 0)
                    wsResumen.Range(filaRes, 1, filaRes, 3).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#f8fafc"));

                filaRes++;
            }

            wsResumen.Range(4, 1, filaRes - 1, 3).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            wsResumen.Range(4, 1, filaRes - 1, 3).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin);
            wsResumen.Columns().AdjustToContents();

            // HOJA 2: RENDIMIENTO POR MÉDICO
            var wsMed = workbook.Worksheets.Add("Rendimiento_Medicos");
            wsMed.Cell(1, 1).Value = "Rendimiento y Cumplimiento por Médico";
            wsMed.Range(1, 1, 1, 6).Merge().Style.Font.SetBold().Font.SetFontSize(14).Font.SetFontColor(XLColor.FromHtml("#0b4199"));

            string[] headersMed = { "Médico", "Especialidad", "Citas Activas", "Citas Realizadas", "Citas Canceladas", "Cumplimiento" };
            for (int i = 0; i < headersMed.Length; i++)
            {
                var cell = wsMed.Cell(3, i + 1);
                cell.Value = headersMed[i];
                cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White);
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#1d70f5"));
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            var medicosDb = await _context.Medicos.ToListAsync();
            int filaMed = 4;
            foreach (var m in medicosDb)
            {
                int act = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Activa);
                int real = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Realizada);
                int canc = todasLasCitas.Count(c => c.MedicoId == m.Id && c.Estado == EstadoCita.Cancelada);
                int cerradas = real + canc;
                string cumplimiento = cerradas > 0 ? $"{Math.Round((double)real / cerradas * 100, 1)}%" : "—";

                wsMed.Cell(filaMed, 1).Value = $"{m.Nombres} {m.Apellidos}";
                wsMed.Cell(filaMed, 2).Value = m.Especialidad;
                wsMed.Cell(filaMed, 3).Value = act;
                wsMed.Cell(filaMed, 4).Value = real;
                wsMed.Cell(filaMed, 5).Value = canc;
                wsMed.Cell(filaMed, 6).Value = cumplimiento;

                wsMed.Range(filaMed, 3, filaMed, 6).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

                if (filaMed % 2 == 0)
                    wsMed.Range(filaMed, 1, filaMed, 6).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#f8fafc"));

                filaMed++;
            }

            wsMed.Range(3, 1, Math.Max(3, filaMed - 1), 6).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            wsMed.Range(3, 1, Math.Max(3, filaMed - 1), 6).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin);
            wsMed.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            var content = stream.ToArray();

            return File(
                content,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Reporte_Estadisticas_CitasMedicas_{DateTime.Now:yyyy-MM-dd}.xlsx"
            );
        }
    }
}