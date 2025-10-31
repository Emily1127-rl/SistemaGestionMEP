using System;
using System.Linq;
using System.Web.Mvc;
using Sistema_Gestion_MEP.Models;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador encargado de la gestión del catálogo de especialidades (entidad Specialty).
    // Solo puede ser accedido por usuarios con el rol "Coordinador".
    [Authorize(Roles = "Coordinador")]
    public class SpecialtyController : Controller
    {
        // Contexto principal de base de datos.
        private readonly ApplicationDbContext db = new ApplicationDbContext();

        // =====================================================
        // LISTAR ESPECIALIDADES
        // =====================================================
        // Muestra la lista de especialidades registradas.
        // Permite filtrar por texto (nombre parcial) y ordena alfabéticamente.
        // Además, pasa a la vista el total de resultados y el texto de búsqueda.
        public ActionResult List(string q = null, string status = null)
        {
            var data = db.Specialties.AsQueryable();

            // Filtro por nombre si el usuario ingresó una búsqueda.
            if (!string.IsNullOrWhiteSpace(q))
                data = data.Where(s => s.Name.Contains(q));

            // Filtro por estado
            if (!string.IsNullOrEmpty(status))
            {
                if (status == "active")
                {
                    data = data.Where(s => s.IsActive);
                }
                else if (status == "inactive")
                {
                    data = data.Where(s => !s.IsActive);
                }
            }

            // Ordenar las especialidades por nombre.
            var list = data.OrderBy(s => s.Name).ToList();

            // Variables auxiliares para la vista.
            ViewBag.Total = list.Count;
            ViewBag.Query = q;
            ViewBag.StatusFilter = status;

            return View(list);
        }

        // =====================================================
        // CREAR ESPECIALIDAD - GET
        // =====================================================
        // Muestra el formulario para crear una nueva especialidad.
        // Inicializa el modelo con el estado activo por defecto.
        public ActionResult Create()
        {
            return View(new Specialty { IsActive = true });
        }

        // =====================================================
        // CREAR ESPECIALIDAD - POST
        // =====================================================
        // Procesa la creación de una nueva especialidad.
        // Valida el modelo recibido y evita duplicados por nombre.
        // Si ya existe una especialidad con el mismo nombre, muestra error.
        // Si la creación es exitosa, guarda el registro y redirige al listado.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Create(Specialty model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Verifica si ya existe una especialidad con el mismo nombre.
            bool exists = db.Specialties.Any(s => s.Name == model.Name);
            if (exists)
            {
                ModelState.AddModelError("Name", "Ya existe una especialidad con ese nombre.");
                return View(model);
            }

            // Guarda la nueva especialidad en la base de datos.
            db.Specialties.Add(model);
            db.SaveChanges();

            TempData["ok"] = "Especialidad creada correctamente.";
            return RedirectToAction("List");
        }

        // =====================================================
        // EDITAR ESPECIALIDAD - GET
        // =====================================================
        // Muestra el formulario para editar una especialidad existente.
        // Carga los datos actuales de la especialidad en el mismo formulario de Create.
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return HttpNotFound();
            }

            var specialty = db.Specialties.Find(id);
            if (specialty == null)
            {
                return HttpNotFound();
            }

            return View("Create", specialty);
        }

        // =====================================================
        // EDITAR ESPECIALIDAD - POST
        // =====================================================
        // Procesa la actualización de una especialidad existente.
        // Valida que el modelo sea válido y que no exista otra especialidad con el mismo nombre.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Edit(Specialty model)
        {
            if (!ModelState.IsValid)
                return View("Create", model);

            var specialty = db.Specialties.Find(model.Id);
            if (specialty == null)
            {
                return HttpNotFound();
            }

            // Verificar si existe otra especialidad con el mismo nombre (excluyendo la actual)
            bool exists = db.Specialties.Any(s => s.Name == model.Name && s.Id != model.Id);
            if (exists)
            {
                ModelState.AddModelError("Name", "Ya existe otra especialidad con ese nombre.");
                return View("Create", model);
            }

            // Actualizar los datos
            specialty.Name = model.Name;
            specialty.IsActive = model.IsActive;

            db.SaveChanges();

            TempData["ok"] = "Especialidad actualizada correctamente.";
            return RedirectToAction("List");
        }

        // =====================================================
        // ELIMINAR ESPECIALIDAD - POST
        // =====================================================
        // Elimina una especialidad si no tiene accesos asociados.
        // Valida que no existan SpecialtyAccess relacionados antes de eliminar.
        [HttpPost, ValidateAntiForgeryToken]
        public JsonResult Delete(int id)
        {
            try
            {
                var specialty = db.Specialties.Find(id);
                if (specialty == null)
                {
                    return Json(new { success = false, message = "Especialidad no encontrada." });
                }

                // Validar que no existan accesos asociados
                var hasAccesses = db.SpecialtyAccesses.Any(sa => sa.SpecialtyId == id);
                if (hasAccesses)
                {
                    return Json(new
                    {
                        success = false,
                        message = "No se puede eliminar la especialidad porque tiene accesos de profesores asociados. Por razones de trazabilidad y auditoría, las especialidades con historial de accesos no pueden ser eliminadas. Considere desactivar la especialidad en su lugar."
                    });
                }

                // Validar que no existan documentos asociados
                var hasDocuments = db.Documents.Any(d => d.SpecialtyId == id);
                if (hasDocuments)
                {
                    return Json(new
                    {
                        success = false,
                        message = "No se puede eliminar la especialidad porque tiene documentos asociados. Por razones de trazabilidad, las especialidades con documentos no pueden ser eliminadas. Considere desactivar la especialidad en su lugar."
                    });
                }

                var specialtyName = specialty.Name;

                // Eliminar la especialidad
                db.Specialties.Remove(specialty);
                db.SaveChanges();

                return Json(new { success = true, message = $"La especialidad '{specialtyName}' ha sido eliminada correctamente." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al eliminar la especialidad: " + ex.Message });
            }
        }

        // =====================================================
        // ACTIVAR/DESACTIVAR ESPECIALIDAD - POST
        // =====================================================
        // Cambia el estado activo/inactivo de una especialidad.
        [HttpPost, ValidateAntiForgeryToken]
        public JsonResult ToggleStatus(int id)
        {
            try
            {
                var specialty = db.Specialties.Find(id);
                if (specialty == null)
                {
                    return Json(new { success = false, message = "Especialidad no encontrada." });
                }

                // Cambiar el estado
                specialty.IsActive = !specialty.IsActive;
                db.SaveChanges();

                var action = specialty.IsActive ? "activada" : "desactivada";
                return Json(new { success = true, message = $"La especialidad '{specialty.Name}' ha sido {action} correctamente.", isActive = specialty.IsActive });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al cambiar el estado: " + ex.Message });
            }
        }

        // =====================================================
        // LIBERAR RECURSOS
        // =====================================================
        // Libera correctamente el contexto de base de datos al cerrar el controlador.
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                db.Dispose();

            base.Dispose(disposing);
        }
    }
}