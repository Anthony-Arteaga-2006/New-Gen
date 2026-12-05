using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CitasMedicas.Data;
using CitasMedicas.Models;

namespace CitasMedicas.Controllers
{
    public class AuthController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AuthController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public IActionResult Login()
        {
            if (User.Identity != null && User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Home");

            return View("~/Views/Home/Login.cshtml");
        }

        [HttpPost]
        public async Task<IActionResult> Login(string username, string password)
        {
            var usuario = await _context.Usuarios
                .Include(u => u.Rol)
                .Include(u => u.Medico)
                .Include(u => u.Paciente)
                .FirstOrDefaultAsync(u => u.Username == username && u.PasswordHash == password && u.Activo);

            if (usuario == null || usuario.Rol == null)
            {
                ViewBag.Error = "Usuario o contraseña incorrectos.";
                return View("~/Views/Home/Login.cshtml");
            }

            string rolNombre = usuario.Rol.Nombre;

            string nombreMostrar = rolNombre switch
            {
                "Medico" => $"Dr(a). {usuario.Medico?.Nombres} {usuario.Medico?.Apellidos} ({usuario.Medico?.Especialidad})",
                "Paciente" => $"{usuario.Paciente?.Nombres} {usuario.Paciente?.Apellidos}",
                _ => "Administrador General"
            };

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
                new Claim(ClaimTypes.Name, nombreMostrar),
                new Claim(ClaimTypes.Role, rolNombre),
                new Claim("MedicoId", usuario.MedicoId?.ToString() ?? ""),
                new Claim("PacienteId", usuario.PacienteId?.ToString() ?? "")
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

            return RedirectToAction("Index", "Home");
        }

        // GET: /Auth/Register
        [HttpGet]
        public IActionResult Register()
        {
            if (User.Identity != null && User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Home");

            return View("~/Views/Home/Register.cshtml");
        }

        // POST: /Auth/Register (Solo permite Paciente o Medico, nunca Admin)
        [HttpPost]
        public async Task<IActionResult> Register(string username, string password, string rol, string ci)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(rol) || string.IsNullOrWhiteSpace(ci))
            {
                ViewBag.Error = "Todos los campos son obligatorios.";
                return View("~/Views/Home/Register.cshtml");
            }

            // Bloqueo explícito: nadie puede registrarse como Admin
            if (rol != "Paciente" && rol != "Medico")
            {
                ViewBag.Error = "Rol no permitido. Solo puedes crear cuentas de Paciente o Médico.";
                return View("~/Views/Home/Register.cshtml");
            }

            // Buscar el rol en la tabla catálogo Rol
            var rolEntidad = await _context.Roles.FirstOrDefaultAsync(r => r.Nombre == rol);
            if (rolEntidad == null)
            {
                ViewBag.Error = "El rol seleccionado no existe en el catálogo del sistema.";
                return View("~/Views/Home/Register.cshtml");
            }

            // Verificar que el nombre de usuario no esté ocupado
            bool existeUsername = await _context.Usuarios.AnyAsync(u => u.Username == username.Trim());
            if (existeUsername)
            {
                ViewBag.Error = "Ese nombre de usuario ya está en uso.";
                return View("~/Views/Home/Register.cshtml");
            }

            int? medicoId = null;
            int? pacienteId = null;

            if (rol == "Medico")
            {
                var medico = await _context.Medicos.FirstOrDefaultAsync(m => m.CI == ci.Trim());
                if (medico == null)
                {
                    ViewBag.Error = "No existe ningún médico registrado con ese número de CI.";
                    return View("~/Views/Home/Register.cshtml");
                }

                if (await _context.Usuarios.AnyAsync(u => u.MedicoId == medico.Id))
                {
                    ViewBag.Error = "Ese médico ya tiene una cuenta creada.";
                    return View("~/Views/Home/Register.cshtml");
                }

                medicoId = medico.Id;
            }
            else if (rol == "Paciente")
            {
                var paciente = await _context.Pacientes.FirstOrDefaultAsync(p => p.CI == ci.Trim());
                if (paciente == null)
                {
                    ViewBag.Error = "No existe ningún paciente registrado con ese número de CI.";
                    return View("~/Views/Home/Register.cshtml");
                }

                if (await _context.Usuarios.AnyAsync(u => u.PacienteId == paciente.Id))
                {
                    ViewBag.Error = "Ese paciente ya tiene una cuenta creada.";
                    return View("~/Views/Home/Register.cshtml");
                }

                pacienteId = paciente.Id;
            }

            var nuevoUsuario = new Usuario
            {
                Username = username.Trim(),
                PasswordHash = password,
                RolId = rolEntidad.Id,
                MedicoId = medicoId,
                PacienteId = pacienteId,
                Activo = true
            };

            _context.Usuarios.Add(nuevoUsuario);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Cuenta creada correctamente. Ya puedes iniciar sesión.";
            return RedirectToAction(nameof(Login));
        }

        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }
    }
}