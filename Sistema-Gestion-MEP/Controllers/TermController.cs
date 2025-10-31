using System;
using System.Linq;
using System.Web.Mvc;
using Sistema_Gestion_MEP.Models;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador encargado de gestionar los periodos académicos (entidad Term).
    // Solo puede ser accedido por usuarios con el rol "Coordinador".
    [Authorize(Roles = "Coordinador")]
    public class TermController : Controller
    {
        // Contexto principal de base de datos.
        private readonly ApplicationDbContext db = new ApplicationDbContext();

        // =====================================================
        // LISTAR PERIODOS
        // =====================================================
        // Muestra la lista de periodos académicos registrados.
        // Permite filtrar por año o por texto en la etiqueta (Label).
        // Los resultados se ordenan por año y luego por orden dentro del año.
        public ActionResult List(int? year, string q)
        {
            var data = db.Terms.AsQueryable();

            // Filtro por año (si se indica).
            if (year.HasValue)
                data = data.Where(t => t.Year == year.Value);

            // Filtro por texto (si se indica).
            if (!string.IsNullOrWhiteSpace(q))
                data = data.Where(t => t.Label.Contains(q));

            // Ordenar resultados por año y orden dentro del año.
            var list = data
                .OrderBy(t => t.Year)
                .ThenBy(t => t.OrderInYear)
                .ToList();

            // Variables auxiliares para la vista.
            ViewBag.Year = year;
            ViewBag.Query = q;
            ViewBag.Total = list.Count;

            // Lista desplegable de años únicos (para filtros en la vista).
            ViewBag.Years = new SelectList(
                db.Terms.Select(t => t.Year).Distinct().OrderBy(y => y).ToList()
            );

            return View(list);
        }

        // =====================================================
        // CREAR PERIODO - GET
        // =====================================================
        // Muestra el formulario para crear un nuevo periodo académico.
        // Inicializa el modelo con el año actual y orden 1 por defecto.
        public ActionResult Create()
        {
            return View(new Term { Year = System.DateTime.UtcNow.Year, OrderInYear = 1 });
        }

        // =====================================================
        // CREAR PERIODO - POST
        // =====================================================
        // Procesa la creación de un nuevo periodo académico.
        // Valida que no existan duplicados (por año, tipo de periodo y orden).
        // Si el modelo no es válido o ya existe un periodo similar, muestra error.
        // Si la creación es exitosa, redirige al listado con un mensaje en TempData.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Create(Term model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Limpiar espacios en blanco del Label
            if (!string.IsNullOrEmpty(model.Label))
            {
                model.Label = model.Label.Trim();
            }

            // VALIDACIÓN: Verificar si ya existe un periodo con el mismo año, tipo y orden
            bool exists = db.Terms.Any(t =>
                t.Year == model.Year &&
                t.Label == model.Label &&
                t.OrderInYear == model.OrderInYear);

            if (exists)
            {
                ModelState.AddModelError("",
                    $"Ya existe un periodo registrado con Año: {model.Year}, Tipo: {model.Label}, Orden: {model.OrderInYear}. " +
                    "No se pueden repetir periodos con la misma combinación.");
                return View(model);
            }

            // Guardar el nuevo periodo en la base de datos.
            db.Terms.Add(model);
            db.SaveChanges();

            TempData["ok"] = "Periodo creado correctamente.";
            return RedirectToAction("List");
        }

        // =====================================================
        // EDITAR PERIODO - GET
        // =====================================================
        // Muestra el formulario para editar un periodo existente.
        // Carga los datos actuales del periodo en el mismo formulario de Create.
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return HttpNotFound();
            }

            var term = db.Terms.Find(id);
            if (term == null)
            {
                return HttpNotFound();
            }

            return View("Create", term);
        }

        // =====================================================
        // EDITAR PERIODO - POST
        // =====================================================
        // Procesa la actualización de un periodo existente.
        // Valida que el modelo sea válido y que no exista otro periodo con la misma combinación.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Edit(Term model)
        {
            if (!ModelState.IsValid)
                return View("Create", model);

            var term = db.Terms.Find(model.Id);
            if (term == null)
            {
                return HttpNotFound();
            }

            // Limpiar espacios en blanco del Label
            if (!string.IsNullOrEmpty(model.Label))
            {
                model.Label = model.Label.Trim();
            }

            // Verificar si existe otro periodo con la misma combinación (excluyendo el actual)
            bool exists = db.Terms.Any(t =>
                t.Year == model.Year &&
                t.Label == model.Label &&
                t.OrderInYear == model.OrderInYear &&
                t.Id != model.Id);

            if (exists)
            {
                ModelState.AddModelError("",
                    $"Ya existe otro periodo registrado con Año: {model.Year}, Tipo: {model.Label}, Orden: {model.OrderInYear}. " +
                    "No se pueden repetir periodos con la misma combinación.");
                return View("Create", model);
            }

            // Actualizar los datos
            term.Year = model.Year;
            term.Label = model.Label;
            term.OrderInYear = model.OrderInYear;
            term.StartDate = model.StartDate;
            term.EndDate = model.EndDate;

            db.SaveChanges();

            TempData["ok"] = "Periodo actualizado correctamente.";
            return RedirectToAction("List");
        }

        // =====================================================
        // ELIMINAR PERIODO - POST
        // =====================================================
        // Elimina un periodo si no tiene accesos asociados.
        // Valida que no existan SpecialtyAccess relacionados antes de eliminar.
        [HttpPost, ValidateAntiForgeryToken]
        public JsonResult Delete(int id)
        {
            try
            {
                var term = db.Terms.Find(id);
                if (term == null)
                {
                    return Json(new { success = false, message = "Periodo no encontrado." });
                }

                // Validar que no existan accesos asociados
                var hasAccesses = db.SpecialtyAccesses.Any(sa => sa.TermId == id);
                if (hasAccesses)
                {
                    return Json(new
                    {
                        success = false,
                        message = "No se puede eliminar el periodo porque tiene accesos de profesores asociados. Por razones de trazabilidad y auditoría, los periodos con historial de accesos no pueden ser eliminados."
                    });
                }

                // Validar que no existan documentos asociados
                var hasDocuments = db.Documents.Any(d => d.TermId == id);
                if (hasDocuments)
                {
                    return Json(new
                    {
                        success = false,
                        message = "No se puede eliminar el periodo porque tiene documentos asociados. Por razones de trazabilidad, los periodos con documentos no pueden ser eliminados."
                    });
                }

                var termDescription = $"{term.Year} - {term.Label} (Orden {term.OrderInYear})";

                // Eliminar el periodo
                db.Terms.Remove(term);
                db.SaveChanges();

                return Json(new { success = true, message = $"El periodo '{termDescription}' ha sido eliminado correctamente." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al eliminar el periodo: " + ex.Message });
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