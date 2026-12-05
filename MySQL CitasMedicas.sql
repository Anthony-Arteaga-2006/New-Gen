-- ============================================================================
-- BASE DE DATOS: CITAS MÉDICAS (ESTRUCTURA NORMALIZADA 3FN, TRIGGERS Y DATOS)
-- ============================================================================

-- 1. Tabla Médicos
CREATE TABLE `Medicos` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `Nombres` VARCHAR(100) NOT NULL,
    `Apellidos` VARCHAR(100) NOT NULL,
    `CI` VARCHAR(20) NOT NULL,
    `Especialidad` VARCHAR(100) NOT NULL,
    `Telefono` VARCHAR(20) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UQ_Medicos_CI` (`CI`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- 2. Tabla Pacientes
CREATE TABLE `Pacientes` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `Nombres` VARCHAR(100) NOT NULL,
    `Apellidos` VARCHAR(100) NOT NULL,
    `CI` VARCHAR(20) NOT NULL,
    `Telefono` VARCHAR(20) NOT NULL,
    `Direccion` VARCHAR(200) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UQ_Pacientes_CI` (`CI`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- 3. Tabla Citas
CREATE TABLE `citas` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `PacienteId` INT NOT NULL,
    `MedicoId` INT NOT NULL,
    `FechaHora` DATETIME(6) NOT NULL,
    `Motivo` TEXT NOT NULL,
    `Estado` ENUM('Activa', 'Cancelada', 'Realizada') NOT NULL DEFAULT 'Activa',
    `FechaCancelacion` DATETIME(6) NULL,
    `MotivoCancelacion` TEXT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_citas_Medicos` FOREIGN KEY (`MedicoId`) REFERENCES `Medicos` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_citas_Pacientes` FOREIGN KEY (`PacienteId`) REFERENCES `Pacientes` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- 4. Tabla Historial
CREATE TABLE `Historial` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `CitaId` INT NOT NULL,
    `Accion` VARCHAR(50) NOT NULL,
    `Detalle` TEXT NOT NULL,
    `FechaRegistro` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Historial_citas` FOREIGN KEY (`CitaId`) REFERENCES `citas` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- 5. Tabla Rol (Catálogo de Perfiles - 3FN)
CREATE TABLE `Rol` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `Nombre` VARCHAR(50) NOT NULL,
    `Descripcion` VARCHAR(200) NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UQ_Rol_Nombre` (`Nombre`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- 6. Tabla Usuarios (Login y Relación con Rol)
CREATE TABLE `Usuarios` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `Username` VARCHAR(50) NOT NULL,
    `PasswordHash` VARCHAR(255) NOT NULL,
    `RolId` INT NOT NULL,
    `MedicoId` INT NULL,
    `PacienteId` INT NULL,
    `Activo` TINYINT(1) NOT NULL DEFAULT 1,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UQ_Usuarios_Username` (`Username`),
    CONSTRAINT `FK_Usuarios_Rol` FOREIGN KEY (`RolId`) REFERENCES `Rol` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_Usuarios_Medicos` FOREIGN KEY (`MedicoId`) REFERENCES `Medicos` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_Usuarios_Pacientes` FOREIGN KEY (`PacienteId`) REFERENCES `Pacientes` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- 7. Triggers y Procedimientos Almacenados
DELIMITER //

CREATE TRIGGER `trg_cita_actualizada` AFTER UPDATE ON `citas`
FOR EACH ROW
BEGIN
    IF OLD.Estado = 'Activa' AND NEW.Estado = 'Cancelada' THEN
        INSERT INTO `Historial` (`CitaId`, `Accion`, `Detalle`, `FechaRegistro`)
        VALUES (
            NEW.Id,
            'Cancelada',
            CONCAT('Cita cancelada. Motivo: ', IFNULL(NEW.MotivoCancelacion, 'Sin especificar')),
            NOW(6)
        );
    ELSEIF OLD.Estado = 'Activa' AND NEW.Estado = 'Realizada' THEN
        INSERT INTO `Historial` (`CitaId`, `Accion`, `Detalle`, `FechaRegistro`)
        VALUES (
            NEW.Id,
            'Realizada',
            CONCAT('Cita cumplida y marcada como realizada. Motivo: ', NEW.Motivo),
            NOW(6)
        );
    ELSE
        INSERT INTO `Historial` (`CitaId`, `Accion`, `Detalle`, `FechaRegistro`)
        VALUES (
            NEW.Id,
            'Modificada',
            CONCAT('Cita actualizada. Motivo actual: ', NEW.Motivo),
            NOW(6)
        );
    END IF;
END //

CREATE PROCEDURE `sp_CancelarCita`(
    IN p_CitaId INT,
    IN p_MotivoCancelacion TEXT
)
BEGIN
    UPDATE `citas`
    SET `Estado` = 'Cancelada',
        `FechaCancelacion` = NOW(6),
        `MotivoCancelacion` = p_MotivoCancelacion
    WHERE `Id` = p_CitaId AND `Estado` = 'Activa';
END //

DELIMITER ;

-- 8. Inserción de Roles (3 registros)
INSERT INTO `Rol` (`Id`, `Nombre`, `Descripcion`) VALUES
(1, 'Admin', 'Administrador general con acceso total a médicos, pacientes, citas y reportes.'),
(2, 'Medico', 'Profesional de salud con acceso a su agenda de consultas y atención.'),
(3, 'Paciente', 'Usuario final habilitado para agendar, consultar y cancelar sus propias citas.');

-- 9. Inserción de Médicos (15 registros)
INSERT INTO `Medicos` (`Nombres`, `Apellidos`, `CI`, `Especialidad`, `Telefono`) VALUES
('Carlos', 'Mendoza', '4512389', 'Cardiología', '70145892'),
('Elena', 'Ríos', '5123490', 'Pediatría', '71236985'),
('Andrés', 'Salazar', '3987412', 'Medicina General', '68954123'),
('Patricia', 'Gómez', '6123874', 'Dermatología', '76589412'),
('Roberto', 'Vargas', '4875123', 'Traumatología', '72365418'),
('Lucía', 'Fernández', '5641238', 'Ginecología', '67412589'),
('Miguel Ángel', 'Torres', '4123987', 'Neurología', '79541236'),
('Gabriela', 'Castro', '6321458', 'Oftalmología', '73698541'),
('Fernando', 'Rojas', '5236987', 'Otorrinolaringología', '65897412'),
('Valeria', 'Paredes', '6458712', 'Endocrinología', '71458963'),
('Carlos', 'Mendoza', '4521890', 'Cardiología', '71548920'),
('Lucía', 'Fernández', '5198432', 'Pediatría', '72984512'),
('Andrés', 'Salazar', '3891245', 'Dermatología', '76412398'),
('Valeria', 'Paredes', '6241890', 'Ginecología', '78541236'),
('Javier', 'Rojas', '4982134', 'Neurología', '70125489');

-- 10. Inserción de Pacientes (16 registros)
INSERT INTO `Pacientes` (`Nombres`, `Apellidos`, `CI`, `Telefono`, `Direccion`) VALUES
('María Fernanda', 'López', '8451236', '71548921', 'Av. Arce #2140, Sopocachi'),
('Jorge Luis', 'Quispe', '7912345', '72014589', 'Calle Comercio #845, Centro'),
('Ana Sofía', 'Vargas', '9123487', '68451239', 'Av. Ballivián #1020, Calacoto'),
('Luis Alberto', 'Mamani', '6543210', '76541289', 'Av. 6 de Marzo #450, El Alto'),
('Camila Andrea', 'Huanca', '7123984', '69854123', 'Calle 21 de Calacoto #312'),
('Diego Armando', 'Condori', '8234561', '73214569', 'Av. Busch #1580, Miraflores'),
('Natalia Belén', 'Chávez', '9345672', '67451238', 'Av. Saavedra #1920, Miraflores'),
('Sebastián Mauricio', 'Paz', '6789123', '78945612', 'Calle Loayza #320, Centro'),
('Daniela Alejandra', 'Soliz', '7456123', '65123987', 'Av. Costanera #510, Obrajes'),
('Mateo Nicolás', 'Zeballos', '8912345', '71236548', 'Av. Montenegro #780, San Miguel'),
('Mateo', 'Gutiérrez', '10451290', '71234567', 'Av. Arce #2140, La Paz'),
('Sofía', 'Quispe', '10923487', '72345678', 'Calle 21 de Calacoto #450'),
('Diego', 'Chávez', '10754321', '73456789', 'Zona Sopocachi, Calle Ecuador'),
('Camila', 'Torrez', '10801234', '74567890', 'Av. Ballivián #1020'),
('Sebastián', 'Mamani', '10689012', '75678901', 'Zona Miraflores, Av. Busch'),
('Valentina', 'Flores', '10945678', '76789012', 'Obrajes, Calle 14');

-- 11. Inserción de Citas Activas
INSERT INTO `citas` (`PacienteId`, `MedicoId`, `FechaHora`, `Motivo`, `Estado`) VALUES
(1,  1,  '2026-11-15 08:30:00', 'Control de presión arterial', 'Activa'),
(2,  2,  '2026-11-15 09:30:00', 'Chequeo pediátrico general', 'Activa'),
(3,  3,  '2026-11-16 10:00:00', 'Consulta médica de rutina', 'Activa'),
(4,  4,  '2026-11-16 11:15:00', 'Revisión dermatológica', 'Activa'),
(5,  5,  '2026-11-17 14:00:00', 'Dolor en rodilla derecha', 'Activa'),
(6,  6,  '2026-11-17 15:30:00', 'Control prenatal mensual', 'Activa'),
(7,  7,  '2026-11-18 09:00:00', 'Evaluación por migrañas', 'Activa'),
(8,  8,  '2026-11-18 10:45:00', 'Examen de agudeza visual', 'Activa'),
(9,  9,  '2026-11-19 16:00:00', 'Congestión nasal persistente', 'Activa'),
(10, 10, '2026-11-20 08:45:00', 'Control de tiroides', 'Activa'),
(2,  2,  '2026-12-05 09:30:00', 'Seguimiento de presión arterial', 'Activa'),
(3,  1,  '2026-12-06 10:00:00', 'Dolor lumbar persistente', 'Activa'),
(4,  3,  '2026-12-07 11:15:00', 'Vacunación y control', 'Activa'),
(5,  4,  '2026-12-08 15:30:00', 'Revisión de tratamiento cutáneo', 'Activa'),
(6,  1,  '2026-12-09 16:00:00', 'Consulta por esguince de tobillo', 'Activa');

-- 12. Inserción de Citas Realizadas
INSERT INTO `citas` (`PacienteId`, `MedicoId`, `FechaHora`, `Motivo`, `Estado`) VALUES
(1, 1, '2026-11-20 09:00:00', 'Control traumatológico de rodilla', 'Realizada'),
(1, 1, '2026-11-25 10:30:00', 'Evaluación de resonancia', 'Realizada'),
(1, 2, '2026-11-28 11:00:00', 'Chequeo cardiológico preventivo', 'Realizada'),
(2, 1, '2026-11-29 15:00:00', 'Rehabilitación física', 'Realizada'),
(3, 3, '2026-11-30 08:30:00', 'Control pediátrico general', 'Realizada'),
(4, 4, '2026-12-01 14:00:00', 'Consulta dermatológica por alergia', 'Realizada'),
(5, 2, '2026-12-02 16:00:00', 'Electrocardiograma de rutina', 'Realizada'),
(6, 5, '2026-12-02 17:30:00', 'Control prenatal mensual', 'Realizada');

-- 13. Inserción de Citas Canceladas
INSERT INTO `citas` (`PacienteId`, `MedicoId`, `FechaHora`, `Motivo`, `Estado`, `FechaCancelacion`, `MotivoCancelacion`) VALUES
(1,  2,  '2026-11-01 09:00:00', 'Consulta cardiológica', 'Cancelada', '2026-10-31 17:20:00', 'El paciente reprogramó por viaje'),
(2,  3,  '2026-11-02 10:30:00', 'Control general',       'Cancelada', '2026-11-02 08:10:00', 'Inconveniente laboral de última hora'),
(3,  4,  '2026-11-03 11:00:00', 'Evaluación cutánea',    'Cancelada', '2026-11-02 19:00:00', 'Cruce de horarios con estudio'),
(4,  5,  '2026-11-04 14:30:00', 'Revisión articular',    'Cancelada', '2026-11-03 12:15:00', 'Paciente solicitó cambio de fecha'),
(5,  6,  '2026-11-05 16:00:00', 'Control ginecológico',  'Cancelada', '2026-11-05 09:40:00', 'Motivos personales'),
(6,  7,  '2026-11-06 08:30:00', 'Consulta neurológica',  'Cancelada', '2026-11-05 18:05:00', 'Falta de resultados de laboratorio'),
(7,  8,  '2026-11-07 10:15:00', 'Control oftalmológico', 'Cancelada', '2026-11-06 15:30:00', 'Reprogramada para la próxima semana'),
(8,  9,  '2026-11-08 15:00:00', 'Revisión auditiva',     'Cancelada', '2026-11-08 11:00:00', 'Mejoría de síntomas'),
(9,  10, '2026-11-09 09:45:00', 'Control hormonal',      'Cancelada', '2026-11-08 20:10:00', 'Imprevisto familiar'),
(10, 1,  '2026-11-10 11:30:00', 'Electrocardiograma',    'Cancelada', '2026-11-09 14:45:00', 'Cambio de especialista'),
(2,  3,  '2026-11-22 10:00:00', 'Control general',       'Cancelada', '2026-11-21 18:00:00', 'Motivos laborales urgentes'),
(3,  4,  '2026-11-24 14:30:00', 'Consulta estética',     'Cancelada', '2026-11-23 20:15:00', 'Motivos laborales urgentes'),
(4,  2,  '2026-11-26 16:00:00', 'Chequeo anual',         'Cancelada', '2026-11-25 12:10:00', 'Motivos laborales urgentes'),
(5,  5,  '2026-11-27 09:00:00', 'Ecografía de control',  'Cancelada', '2026-11-26 19:00:00', 'Viaje imprevisto'),
(6,  1,  '2026-12-01 11:00:00', 'Terapia física',        'Cancelada', '2026-12-01 07:45:00', 'Problemas de transporte');

-- 14. Sincronización inicial del Historial de Movimientos
INSERT INTO `Historial` (`CitaId`, `Accion`, `Detalle`, `FechaRegistro`)
SELECT `Id`, 'Realizada', CONCAT('Cita realizada: ', `Motivo`), `FechaHora`
FROM `citas`
WHERE `Estado` = 'Realizada';

INSERT INTO `Historial` (`CitaId`, `Accion`, `Detalle`, `FechaRegistro`)
SELECT `Id`, 'Cancelada', CONCAT('Cancelada: ', COALESCE(`MotivoCancelacion`, 'Sin motivo')), COALESCE(`FechaCancelacion`, NOW(6))
FROM `citas`
WHERE `Estado` = 'Cancelada';

-- 15. Usuarios del Sistema (Login con RolId: 1=Admin, 2=Medico, 3=Paciente)
INSERT INTO `Usuarios` (`Username`, `PasswordHash`, `RolId`, `MedicoId`, `PacienteId`) VALUES
('anto', '2006', 1, NULL, NULL),
('dr_carlos', 'med2026', 2, 1, NULL),
('pac_ana', 'pac2026', 3, NULL, 1);