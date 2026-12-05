# New-Gen — Sistema de Gestión de Citas Médicas

Aplicación web desarrollada en **ASP.NET Core MVC (.NET 10.0)** conectada actualmente a **MySQL en la nube (Aiven)** (con soporte opcional para **MariaDB / MySQL local**) mediante **Entity Framework Core**. Permite administrar médicos, pacientes y citas médicas desde una interfaz unificada con control de acceso por roles, registrando automáticamente cada movimiento en un historial de auditoría y exportando reportes ejecutivos en Excel con gráficos estadísticos.

---

## 1. ¿Qué hace el programa?

El sistema centraliza la operación diaria de un consultorio o clínica en cinco módulos integrados con acceso diferenciado por rol (**Administrador**, **Médico** y **Paciente**):

- **Control de Acceso y Roles:** Autenticación y autorización según el perfil del usuario: el **Administrador** gestiona todo el sistema y visualiza la auditoría; el **Médico** atiende sus citas asignadas y las marca como realizadas; el **Paciente** agenda y consulta sus propias citas.
- **Gestión de Médicos:** Permite registrar, consultar, editar y eliminar profesionales de la salud junto con su especialidad.
- **Gestión de Pacientes:** Administra el registro de pacientes con su nombre completo y documento de identidad (CI).
- **Gestión Unificada de Citas:** Presenta en una sola pantalla todas las citas del sistema con filtros rápidos (**Activas**, **Realizadas**, **Canceladas** y **Todas**), permitiendo agendar nuevas consultas, modificar horarios, marcar consultas como realizadas o anular citas indicando un motivo.
- **Estadísticas y Reportería Ejecutiva (Excel + Gráficos):** Módulo analítico web y exportación de libros Excel multi-hoja (`ClosedXML` + `ScottPlot`) con tarjetas KPI, fórmulas nativas, proyecciones de demanda y gráficos estadísticos incrustados (torta, barras horizontales y barras agrupadas).
- **Historial de Movimientos (Auditoría):** Bitácora automática visible para el administrador ubicada debajo de la tabla de citas que guarda cada acción realizada (`Creada`, `Editada`, `Realizada`, `Cancelada`), el detalle del cambio y la fecha/hora exacta.

---

## 2. ¿Cómo funciona internamente?

### Evolución y Arquitectura de Base de Datos (Creación Inicial -> Nube Aiven + Herencia TPT)
El proyecto utiliza el patrón **Table-per-Type (TPT)** de Entity Framework Core sobre la base de datos `citas_medicas_db`. En una primera etapa la base de datos se creó de forma local mediante migraciones de Entity Framework Core y script SQL, y posteriormente se migró y desplegó en la nube de **Aiven MySQL** para que todo el equipo y la aplicación trabajen conectados a una base de datos centralizada en tiempo real:

1. **Tabla Base (`citas`):** Almacena los datos comunes de cualquier consulta (`PacienteId`, `MedicoId`, `FechaHora`, `Motivo` y `Estado`).
2. **Citas Activas (`citasagregadas`):** Hereda el `Id` de `citas`. Cuando se agenda una cita, se inserta aquí y se muestra con estado **Activa**.
3. **Citas Anuladas (`citascanceladas`) y Realizadas:** Hereda el `Id` de `citas` y guarda `FechaHoraOriginal`, `FechaCancelacion` y `MotivoCancelacion`. Al cancelar una cita desde la web, se ejecuta el procedimiento almacenado `sp_CancelarCita` para moverla de `citasagregadas` a `citascanceladas` sin perder su registro base. Al marcar una cita como **Realizada**, se actualiza su estado y se garantiza el respaldo automático en la bitácora.
4. **Auditoría (`Historial`):** Cada vez que el usuario crea, edita, realiza o cancela una cita en la web, el sistema inserta automáticamente un registro vinculado a esa cita.

### Motor de Reportes Ejecutivos y Gráficos
- **Dashboard Estadístico (`EstadisticasController/ExportarExcel`):** Genera un libro `.xlsx` con 3 hojas (`Dashboard_Ejecutivo`, `Rendimiento_Medicos` y `Proyeccion_Trimestral`), tarjetas KPI, fórmulas dinámicas (`SUM`, `IF`, `ROUND`), gráfico de torta de distribución porcentual, barras horizontales de cumplimiento por médico y proyección trimestral (+6% de crecimiento mensual y escenario meta +15%).
- **Reporte Operativo (`CitasController/ExportarExcel`):** Exporta el listado filtrado con formato tipo semáforo por estado, una hoja `Proyeccion_Operativa` de carga horaria por especialidad con gráfico de participación porcentual y la hoja `Historial_Movimientos` (exclusiva para administradores).

---

## 3. Requisitos del Sistema

- **Entorno de Desarrollo:**
  - SDK de **.NET 10.0**
  - Visual Studio Code (con extensiones *C#* y *C# Dev Kit*)
- **Base de Datos y Servidor:**
  - Instancia en la nube de **Aiven MySQL** (configuración activa y principal del proyecto) o **MariaDB / MySQL Server** local (a través de XAMPP).
- **Paquetes NuGet instalados:**
  - `Microsoft.EntityFrameworkCore`
  - `Microsoft.EntityFrameworkCore.Tools`
  - `Pomelo.EntityFrameworkCore.MySql`
  - `ClosedXML`
  - `ScottPlot`

---

## 4. Configuración y Conexión

- **Cadena de conexión en `appsettings.json`:**
  - *Opción A (Nube - Aiven MySQL — Configuración Actual):* Ya viene configurada por defecto en `appsettings.json` con el servidor, puerto, SSL y credenciales de Aiven para conectarse directamente a la base compartida en la nube sin necesidad de levantar servidores locales.
  - *Opción B (Local - XAMPP / MariaDB):* Si deseas crear una base de datos local desde cero para pruebas aisladas, ajusta `appsettings.json` así:
    ```json
    "ConnectionStrings": {
      "DefaultConnection": "Server=localhost;Database=citas_medicas_db;User=root;Password=;"
    }
    ```

- **Registro del servicio en `Program.cs`:**
  ```csharp
  builder.Services.AddDbContext<ApplicationDbContext>(options =>
      options.UseMySql(
          builder.Configuration.GetConnectionString("DefaultConnection"),
          ServerVersion.AutoDetect(builder.Configuration.GetConnectionString("DefaultConnection"))
      )
  );
  ```

---

## 5. Lista Completa de Comandos Terminal (.NET CLI)

Si deseas crear la base de datos desde cero en otro servidor o entorno local, puedes usar el script incluido en `Database/script_base_datos.sql` o ejecutar los siguientes comandos paso a paso en la terminal de VS Code:

- **Instalar paquetes de la base de datos y reportería (si inicias un proyecto limpio):**
  ```bash
  dotnet add package Pomelo.EntityFrameworkCore.MySql
  dotnet add package Microsoft.EntityFrameworkCore.Tools
  dotnet add package ClosedXML
  dotnet add package ScottPlot
  ```

- **Configurar herramientas de Entity Framework Core:**
  ```bash
  dotnet new tool-manifest
  dotnet tool install dotnet-ef
  ```

- **Crear y aplicar migraciones para generar las tablas en MySQL / MariaDB (paso usado en la creación inicial):**
  ```bash
  dotnet ef migrations add InitialCreate
  dotnet ef database update
  ```
  *(Si usas manifiesto local de herramientas, ejecuta `dotnet tool run dotnet-ef database update`).*

- **Limpiar, restaurar y compilar el proyecto:**
  ```bash
  dotnet clean
  dotnet restore
  dotnet build
  ```

- **Iniciar y detener la aplicación web:**
  ```bash
  dotnet run
  ```
  *(Presiona `Ctrl + C` en la terminal para detener el servidor).*

---

## 6. Guía de Ejecución y Manejo

1. **Preparar entorno:** Como el sistema ya está conectado a **Aiven Cloud**, solo asegúrate de tener conexión a Internet (no necesitas encender XAMPP ni ejecutar migraciones porque las tablas ya existen en la nube). Si trabajas en modo local con XAMPP, inicia el servicio **MySQL** en el panel de control.
2. **Ejecutar el sistema:** Abre una terminal en la carpeta raíz del proyecto, ejecuta `dotnet run` y abre en tu navegador la URL indicada (por ejemplo, `http://localhost:5000`).
3. **Flujo de trabajo en la web:**
   - **Inicio de Sesión por Rol:** Ingresa como **Administrador**, **Médico** o **Paciente** según las vistas y permisos asignados.
   - **Médicos:** Registrar, listar, actualizar y eliminar médicos con su especialidad.
   - **Pacientes:** Administrar el registro de pacientes (nombre y documento).
   - **Citas:** Agendar nuevas consultas asociando paciente, médico, fecha/hora y motivo; filtrar por estado (*Activas*, *Realizadas*, *Canceladas*, *Todas*); editar citas, marcarlas como realizadas o cancelarlas registrando el motivo.
   - **Estadísticas y Excel:** Consultar el tablero de indicadores en pantalla y descargar los reportes ejecutivos en Excel desde **Citas** y **Estadísticas** para visualizar KPIs, proyecciones y gráficos.
   - **Historial de Movimientos:** Verificar en la tabla inferior (como Administrador) la bitácora automática de cada operación realizada.

---

## 7. Advertencias y Buenas Prácticas de Seguridad (Qué NO hacer)

Dado que el equipo comparte una misma base de datos en la nube (**Aiven MySQL**), ten en cuenta las siguientes restricciones para evitar pérdida de datos o brechas de seguridad:

- **NO cambiar el repositorio a Público:** El archivo `appsettings.json` contiene las credenciales directas de conexión a Aiven. Mantén siempre el repositorio en modo **Private**; si en algún momento necesitas hacerlo público, elimina primero las contraseñas del historial o agrégalo al `.gitignore`.
- **NO modificar ni eliminar registros manualmente desde SQL sin respetar la herencia TPT:** Evita borrar filas directamente en `citasagregadas` o `citascanceladas` sin actualizar la tabla padre `citas` (y viceversa), ya que romperías la integridad de Entity Framework Core al cargar las vistas.
- **NO ejecutar `dotnet ef database update` con migraciones destructivas sobre producción:** La base de datos en Aiven ya está creada y operativa; antes de aplicar cambios de esquema en la base compartida, pruébalos en una base local (XAMPP/MariaDB) y avisa al equipo para no sobrescribir tablas existentes.
- **NO subir cambios sin hacer `git pull` previo:** Descarga siempre los últimos cambios (`git pull --rebase origin main`) antes de hacer `git push` para evitar conflictos en los controladores o en el archivo `ApplicationDbContext.cs`.
- **NO eliminar registros de `Historial`:** La tabla `Historial` funciona como bitácora de auditoría del sistema; nunca debe limpiarse ni alterarse manualmente durante la operación normal.
