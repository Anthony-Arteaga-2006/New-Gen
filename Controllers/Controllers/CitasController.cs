using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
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

        // Vista unificada con filtro: Activas, Canceladas, Todas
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
    }
}