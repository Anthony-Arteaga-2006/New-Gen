using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CitasMedicas.Models
{
    [Table("Usuarios")]
    public class Usuario
    {
        public int Id { get; set; }

        [Required, StringLength(50)]
        public string Username { get; set; } = string.Empty;

        [Required, StringLength(255)]
        public string PasswordHash { get; set; } = string.Empty;

        [Required]
        public string Rol { get; set; } = "Paciente"; // Admin, Medico, Paciente

        public int? MedicoId { get; set; }
        public Medico? Medico { get; set; }

        public int? PacienteId { get; set; }
        public Paciente? Paciente { get; set; }

        public bool Activo { get; set; } = true;
    }
}