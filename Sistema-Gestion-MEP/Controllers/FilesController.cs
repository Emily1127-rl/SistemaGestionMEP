using System;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using Microsoft.AspNet.Identity;
using Sistema_Gestion_MEP.Models;
using System.Collections.Generic;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador encargado de gestionar documentos del sistema (plantillas y entregas).
    // Permite a los coordinadores subir plantillas y a los profesores subir entregas o visualizar archivos según su acceso.

    public class FilesController : Controller
    {
        // Contexto principal de base de datos.
        private readonly ApplicationDbContext _db = new ApplicationDbContext();

        // Directorios base del sistema.
        private const string TEMPLATES_DIR = "~/App_Data/templates";
        private const string SUBMISSIONS_DIR = "~/App_Data/submissions";

        // =====================================================
        // LISTADO DE PLANTILLAS (COORDINADOR)
        // =====================================================
        // Muestra la tabla de plantillas subidas con filtros opcionales por especialidad, periodo y estado.
        [Authorize(Roles = "Coordinador")]
        public ActionResult List(int? specialtyId, int? termId, string status = null)
        {
            var query = _db.Documents.Where(d => d.Type == 1).AsQueryable();

            // Filtros opcionales
            if (specialtyId.HasValue)
                query = query.Where(d => d.SpecialtyId == specialtyId.Value);

            if (termId.HasValue)
                query = query.Where(d => d.TermId == termId.Value);

            // Filtro por estado
            if (!string.IsNullOrEmpty(status))
            {
                if (status == "active")
                {
                    query = query.Where(d => d.IsActive);
                }
                else if (status == "inactive")
                {
                    query = query.Where(d => !d.IsActive);
                }
            }

            // Proyección al ViewModel
            var documents = query
                .Include(d => d.Specialty)
                .Include(d => d.Term)
                .OrderByDescending(d => d.UploadedAtUtc)
                .Select(d => new DocumentListViewModel
                {
                    Id = d.Id,
                    FileName = d.FileName,
                    SpecialtyName = d.Specialty.Name,
                    TermLabel = d.Term.Label + " " + d.Term.Year,
                    PriceCRC = d.PriceCRC,
                    FileSizeBytes = d.FileSizeBytes,
                    UploadedAtUtc = d.UploadedAtUtc,
                    IsActive = d.IsActive,
                    SpecialtyId = d.SpecialtyId.Value,
                    TermId = d.TermId.Value
                })
                .ToList();

            // Fuente para filtro de especialidades
            ViewBag.SpecialtyId = new SelectList(_db.Specialties.Where(s => s.IsActive).OrderBy(s => s.Name), "Id", "Name", specialtyId);

            // Fuente para filtro de periodos
            var terms = _db.Terms
                .OrderByDescending(t => t.Year).ThenBy(t => t.OrderInYear)
                .ToList();

            var termSelectItems = terms.Select(t => new SelectListItem
            {
                Value = t.Id.ToString(),
                Text = t.Year + " - " + t.Label,
                Selected = termId.HasValue && t.Id == termId.Value
            }).ToList();

            ViewBag.TermId = termSelectItems;
            ViewBag.Total = documents.Count;
            ViewBag.StatusFilter = status;

            return View(documents);
        }

        // =====================================================
        // SUBIR PLANTILLA (COORDINADOR) - GET
        // =====================================================
        // Muestra el formulario para subir una nueva plantilla PDF.
        // Carga los combos de especialidades y periodos académicos.
        [Authorize(Roles = "Coordinador")]
        public ActionResult UploadTemplate()
        {
            // Solo mostrar especialidades activas
            ViewBag.SpecialtyId = new SelectList(_db.Specialties.Where(s => s.IsActive).OrderBy(s => s.Name), "Id", "Name");

            var terms = _db.Terms
                .OrderByDescending(t => t.Year).ThenBy(t => t.OrderInYear)
                .ToList();

            var termSelectItems = terms.Select(t => new SelectListItem
            {
                Value = t.Id.ToString(),
                Text = t.Year + " - " + t.Label
            }).ToList();

            ViewBag.TermId = termSelectItems;

            return View(new Document { IsActive = true });
        }

        // =====================================================
        // SUBIR PLANTILLA (COORDINADOR) - POST
        // =====================================================
        // Procesa la subida de la plantilla PDF seleccionada.
        // Valida tipo de archivo, precio, y existencia de la especialidad/periodo.
        [HttpPost, Authorize(Roles = "Coordinador"), ValidateAntiForgeryToken]
        public ActionResult UploadTemplate(int SpecialtyId, int TermId, decimal? PriceCRC, bool IsActive, HttpPostedFileBase file)
        {
            if (file == null || file.ContentLength == 0)
            {
                TempData["err"] = "Debe seleccionar un archivo PDF.";
                return RedirectToAction("UploadTemplate");
            }

            if (!IsPdf(file))
            {
                TempData["err"] = "Solo se permiten archivos PDF.";
                return RedirectToAction("UploadTemplate");
            }

            if (PriceCRC.HasValue && PriceCRC.Value < 0)
            {
                TempData["err"] = "El precio no puede ser negativo.";
                return RedirectToAction("UploadTemplate");
            }

            var specialty = _db.Specialties.Find(SpecialtyId);
            var term = _db.Terms.Find(TermId);

            if (specialty == null || term == null)
            {
                TempData["err"] = "La especialidad o periodo seleccionado no existe.";
                return RedirectToAction("UploadTemplate");
            }

            // Guardar archivo físico.
            EnsureDir(TEMPLATES_DIR);
            var originalName = Path.GetFileName(file.FileName);
            var safeName = MakeSafeFileName(originalName);
            var uniqueName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{safeName}";

            var relPath = $"{VirtualPathUtility.ToAbsolute(TEMPLATES_DIR).TrimEnd('/')}/{uniqueName}";
            var absPath = Server.MapPath(relPath);
            file.SaveAs(absPath);

            // Registrar documento en base de datos.
            var doc = new Document
            {
                Type = 1,
                OwnerUserId = null,
                SpecialtyId = SpecialtyId,
                TermId = TermId,
                FileName = originalName,
                StoredPath = relPath,
                FileSizeBytes = file.ContentLength,
                UploadedAtUtc = DateTime.UtcNow,
                PriceCRC = PriceCRC,
                IsActive = IsActive
            };

            _db.Documents.Add(doc);
            _db.SaveChanges();

            var priceText = PriceCRC.HasValue && PriceCRC.Value > 0
                ? $" (Precio: {PriceCRC.Value:C0})"
                : " (Gratis)";

            var statusText = IsActive ? "Activo" : "Inactivo";

            LogActivity("Upload", "Document", doc.Id.ToString(),
                $"Plantilla {originalName} - {specialty.Name} - {term.Label} {term.Year}{priceText} - Estado: {statusText}", true);

            TempData["ok"] = $"Plantilla subida correctamente para {specialty.Name} - {term.Label} {term.Year}.";
            return RedirectToAction("List");
        }

        // =====================================================
        // EDITAR PLANTILLA (COORDINADOR) - GET
        // =====================================================
        // Muestra el formulario para editar una plantilla existente.
        [Authorize(Roles = "Coordinador")]
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return HttpNotFound();
            }

            var document = _db.Documents
                .Include(d => d.Specialty)
                .Include(d => d.Term)
                .FirstOrDefault(d => d.Id == id && d.Type == 1);

            if (document == null)
            {
                return HttpNotFound();
            }

            // Cargar todas las especialidades para edición
            ViewBag.SpecialtyId = new SelectList(_db.Specialties.Where(s => s.IsActive).OrderBy(s => s.Name), "Id", "Name", document.SpecialtyId);

            var terms = _db.Terms
                .OrderByDescending(t => t.Year).ThenBy(t => t.OrderInYear)
                .ToList();

            var termSelectItems = terms.Select(t => new SelectListItem
            {
                Value = t.Id.ToString(),
                Text = t.Year + " - " + t.Label,
                Selected = t.Id == document.TermId
            }).ToList();

            ViewBag.TermId = termSelectItems;

            return View("UploadTemplate", document);
        }

        // =====================================================
        // EDITAR PLANTILLA (COORDINADOR) - POST
        // =====================================================
        // Procesa la actualización de una plantilla existente.
        [HttpPost, Authorize(Roles = "Coordinador"), ValidateAntiForgeryToken]
        public ActionResult Edit(Document model, HttpPostedFileBase file)
        {
            if (!ModelState.IsValid)
            {
                PopulateEditSelects(model.SpecialtyId, model.TermId);
                return View("UploadTemplate", model);
            }

            var document = _db.Documents.Find(model.Id);
            if (document == null || document.Type != 1)
            {
                return HttpNotFound();
            }

            var specialty = _db.Specialties.Find(model.SpecialtyId);
            var term = _db.Terms.Find(model.TermId);

            if (specialty == null || term == null)
            {
                TempData["err"] = "La especialidad o periodo seleccionado no existe.";
                PopulateEditSelects(model.SpecialtyId, model.TermId);
                return View("UploadTemplate", model);
            }

            // Si se sube un nuevo archivo, reemplazar el existente
            if (file != null && file.ContentLength > 0)
            {
                if (!IsPdf(file))
                {
                    TempData["err"] = "Solo se permiten archivos PDF.";
                    PopulateEditSelects(model.SpecialtyId, model.TermId);
                    return View("UploadTemplate", model);
                }

                // Eliminar archivo anterior
                var oldPath = Server.MapPath(document.StoredPath);
                if (System.IO.File.Exists(oldPath))
                {
                    try
                    {
                        System.IO.File.Delete(oldPath);
                    }
                    catch { }
                }

                // Guardar nuevo archivo
                EnsureDir(TEMPLATES_DIR);
                var originalName = Path.GetFileName(file.FileName);
                var safeName = MakeSafeFileName(originalName);
                var uniqueName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{safeName}";

                var relPath = $"{VirtualPathUtility.ToAbsolute(TEMPLATES_DIR).TrimEnd('/')}/{uniqueName}";
                var absPath = Server.MapPath(relPath);
                file.SaveAs(absPath);

                document.FileName = originalName;
                document.StoredPath = relPath;
                document.FileSizeBytes = file.ContentLength;
            }

            // Actualizar los datos
            document.SpecialtyId = model.SpecialtyId;
            document.TermId = model.TermId;
            document.PriceCRC = model.PriceCRC;
            document.IsActive = model.IsActive;

            _db.SaveChanges();

            LogActivity("Edit", "Document", document.Id.ToString(),
                $"Plantilla actualizada: {document.FileName}", true);

            TempData["ok"] = "Plantilla actualizada correctamente.";
            return RedirectToAction("List");
        }

        // =====================================================
        // ACTIVAR/DESACTIVAR PLANTILLA - POST
        // =====================================================
        // Cambia el estado activo/inactivo de una plantilla.
        // Al desactivar, elimina los items del carrito asociados.
        [HttpPost, Authorize(Roles = "Coordinador"), ValidateAntiForgeryToken]
        public JsonResult ToggleStatus(int id)
        {
            try
            {
                var document = _db.Documents.Find(id);
                if (document == null || document.Type != 1)
                {
                    return Json(new { success = false, message = "Plantilla no encontrada." });
                }

                document.IsActive = !document.IsActive;

                // Si se desactiva el documento, eliminar items del carrito
                int cartItemsCount = 0;
                if (!document.IsActive)
                {
                    var cartItems = _db.CartItems.Where(c => c.DocumentId == id).ToList();
                    cartItemsCount = cartItems.Count;
                    if (cartItems.Any())
                    {
                        _db.CartItems.RemoveRange(cartItems);
                    }
                }

                _db.SaveChanges();

                var action = document.IsActive ? "activada" : "desactivada";
                var cartMessage = cartItemsCount > 0
                    ? $" Se eliminaron {cartItemsCount} item(s) del carrito."
                    : "";

                LogActivity("ToggleStatus", "Document", id.ToString(),
                    $"Plantilla {document.FileName} {action}{cartMessage}", true);

                return Json(new
                {
                    success = true,
                    message = $"La plantilla '{document.FileName}' ha sido {action} correctamente.{cartMessage}",
                    isActive = document.IsActive
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al cambiar el estado: " + ex.Message });
            }
        }

        // =====================================================
        // ELIMINAR PLANTILLA - POST
        // =====================================================
        // Elimina una plantilla, items del carrito y desvincula de pagos registrados.
        [HttpPost, Authorize(Roles = "Coordinador"), ValidateAntiForgeryToken]
        public JsonResult Delete(int id)
        {
            try
            {
                var document = _db.Documents.Find(id);
                if (document == null || document.Type != 1)
                {
                    return Json(new { success = false, message = "Plantilla no encontrada." });
                }

                // Verificar si tiene pagos asociados
                var hasPayments = _db.PaymentSimulations.Any(p => p.DocumentId == id);

                if (hasPayments)
                {
                    // Desvincular de los pagos (poner DocumentId en null)
                    var payments = _db.PaymentSimulations.Where(p => p.DocumentId == id).ToList();
                    foreach (var payment in payments)
                    {
                        payment.DocumentId = null;
                        // Mantener DocumentName para referencia histórica
                    }
                }

                // Eliminar items del carrito asociados
                var cartItems = _db.CartItems.Where(c => c.DocumentId == id).ToList();
                var cartItemsCount = cartItems.Count;
                if (cartItems.Any())
                {
                    _db.CartItems.RemoveRange(cartItems);
                }

                var fileName = document.FileName;

                // Eliminar archivo físico
                var physicalPath = Server.MapPath(document.StoredPath);
                if (System.IO.File.Exists(physicalPath))
                {
                    try
                    {
                        System.IO.File.Delete(physicalPath);
                    }
                    catch { }
                }

                // Eliminar registro de BD
                _db.Documents.Remove(document);
                _db.SaveChanges();

                var message = $"La plantilla '{fileName}' ha sido eliminada correctamente.";

                if (hasPayments)
                {
                    message += " Se mantiene el historial de compras.";
                }

                if (cartItemsCount > 0)
                {
                    message += $" Se eliminaron {cartItemsCount} item(s) del carrito.";
                }

                LogActivity("Delete", "Document", id.ToString(),
                    $"Plantilla eliminada: {fileName}. Items del carrito eliminados: {cartItemsCount}", true);

                return Json(new { success = true, message = message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al eliminar la plantilla: " + ex.Message });
            }
        }

        // =====================================================
        // DESCARGAR DOCUMENTOS (PLANTILLAS Y ENTREGAS)
        // =====================================================
        // Permite descargar un documento si el usuario tiene permisos de acceso.
        // Valida el tipo (plantilla o entrega) y la existencia física del archivo.
        [Authorize]
        public ActionResult Download(int id)
        {
            var userId = User.Identity.GetUserId();
            var doc = _db.Documents.FirstOrDefault(d => d.Id == id);

            if (doc == null)
            {
                TempData["err"] = "Documento no encontrado.";
                return RedirectToAction("Index", "Home");
            }

            // Verificación de permisos para plantillas.
            if (doc.Type == 1)
            {
                if (!User.IsInRole("Coordinador"))
                {
                    var hasAccess = _db.SpecialtyAccesses.Any(a =>
                        a.UserId == userId &&
                        a.SpecialtyId == doc.SpecialtyId &&
                        a.TermId == doc.TermId &&
                        a.IsActive);

                    if (!hasAccess)
                    {
                        TempData["err"] = "No tiene acceso a esta plantilla.";
                        LogActivity("Download", "Document", doc.Id.ToString(), "Sin acceso", false);
                        return RedirectToAction("MyAccess", "Access");
                    }

                    // Verificar que la plantilla esté activa
                    if (!doc.IsActive)
                    {
                        TempData["err"] = "Esta plantilla no está disponible actualmente.";
                        return RedirectToAction("MyAccess", "Access");
                    }

                    var price = doc.PriceCRC ?? 0m;
                    if (price > 0m)
                    {
                        var payment = _db.PaymentSimulations.FirstOrDefault(p =>
                            p.UserId == userId &&
                            p.DocumentId == doc.Id &&
                            p.PaymentType == "Document");

                        var paid = payment != null &&
                                   string.Equals(payment.Status, "Paid", StringComparison.OrdinalIgnoreCase);

                        if (!paid)
                        {
                            TempData["err"] = $"Debe simular el pago ({price:C0}) antes de descargar este documento.";
                            return RedirectToAction("MyAccess", "Access");
                        }
                    }
                }
            }
            // Verificación de permisos para entregas.
            else if (doc.Type == 2)
            {
                if (!User.IsInRole("Coordinador"))
                {
                    if (!string.Equals(doc.OwnerUserId, userId, StringComparison.Ordinal))
                    {
                        TempData["err"] = "No tiene permisos para descargar esta entrega.";
                        LogActivity("Download", "Document", doc.Id.ToString(), "Entrega sin permiso", false);
                        return RedirectToAction("Index", "Home");
                    }
                }
            }

            var physical = MapPathSafe(doc.StoredPath);
            if (!System.IO.File.Exists(physical))
            {
                TempData["err"] = "El archivo físico no existe en el servidor.";
                LogActivity("Download", "Document", doc.Id.ToString(), "Archivo no encontrado", false);
                return RedirectToAction("Index", "Home");
            }

            LogActivity("Download", "Document", doc.Id.ToString(), $"Descarga {doc.FileName}", true);
            return File(physical, "application/pdf", doc.FileName);
        }

        // =====================================================
        // VISTA PREVIA DE PDF (PROFESOR)
        // =====================================================
        // Muestra la vista previa del documento si el profesor tiene acceso válido.
        [Authorize(Roles = "Profesor")]
        public ActionResult Preview(int id)
        {
            var userId = User.Identity.GetUserId();
            var doc = _db.Documents.FirstOrDefault(d => d.Id == id);

            if (doc == null)
            {
                TempData["err"] = "Documento no encontrado.";
                return RedirectToAction("MyAccess", "Access");
            }

            var hasAccess = _db.SpecialtyAccesses.Any(a =>
                a.UserId == userId &&
                a.SpecialtyId == doc.SpecialtyId &&
                a.TermId == doc.TermId &&
                a.IsActive);

            if (!hasAccess)
            {
                TempData["err"] = "No tiene permisos para ver este documento.";
                return RedirectToAction("MyAccess", "Access");
            }

            // Verificar que la plantilla esté activa
            if (!doc.IsActive)
            {
                TempData["err"] = "Esta plantilla no está disponible actualmente.";
                return RedirectToAction("MyAccess", "Access");
            }

            var filePath = MapPathSafe(doc.StoredPath);
            if (!System.IO.File.Exists(filePath))
            {
                LogActivity("Preview", "Document", id.ToString(), $"Error: Archivo no encontrado - {doc.FileName}", false);
                TempData["err"] = "El archivo no se encuentra en el servidor.";
                return RedirectToAction("MyAccess", "Access");
            }

            LogActivity("Preview", "Document", id.ToString(), $"Vista previa: {doc.FileName}", true);
            ViewBag.DocumentId = id;
            ViewBag.DocumentName = doc.FileName;

            return View();
        }

        // Devuelve el contenido binario del PDF para el visor embebido.
        [Authorize(Roles = "Profesor")]
        public ActionResult GetPdfData(int id)
        {
            var userId = User.Identity.GetUserId();
            var doc = _db.Documents.FirstOrDefault(d => d.Id == id);

            if (doc == null)
                return HttpNotFound();

            var hasAccess = _db.SpecialtyAccesses.Any(a =>
                a.UserId == userId &&
                a.SpecialtyId == doc.SpecialtyId &&
                a.TermId == doc.TermId &&
                a.IsActive);

            if (!hasAccess || !doc.IsActive)
                return new HttpUnauthorizedResult();

            var filePath = MapPathSafe(doc.StoredPath);
            if (!System.IO.File.Exists(filePath))
                return HttpNotFound();

            var fileBytes = System.IO.File.ReadAllBytes(filePath);
            return File(fileBytes, "application/pdf");
        }

        // =====================================================
        // SUBIR ENTREGA (PROFESOR)
        // =====================================================
        // Muestra el formulario para subir una entrega asociada a un acceso vigente.
        [Authorize(Roles = "Profesor")]
        public ActionResult UploadSubmission()
        {
            var userId = User.Identity.GetUserId();

            var myAccess = _db.SpecialtyAccesses
                .Where(a => a.UserId == userId && a.IsActive)
                .Select(a => new
                {
                    a.Id,
                    Label = a.Specialty.Name + " - " + a.Term.Label + " " + a.Term.Year,
                    a.DeadlineUtc
                })
                .ToList();

            ViewBag.SpecialtyAccessId = new SelectList(myAccess, "Id", "Label");
            return View();
        }

        // Procesa la subida de una entrega PDF por parte del profesor.
        // Valida acceso, fecha límite y guarda el archivo físico y registro.
        [HttpPost, Authorize(Roles = "Profesor"), ValidateAntiForgeryToken]
        public ActionResult UploadSubmission(int SpecialtyAccessId, HttpPostedFileBase file)
        {
            var userId = User.Identity.GetUserId();

            if (file == null || file.ContentLength == 0 || !IsPdf(file))
            {
                TempData["err"] = "Debe seleccionar un archivo PDF válido.";
                return RedirectToAction("UploadSubmission");
            }

            var access = _db.SpecialtyAccesses.FirstOrDefault(a =>
                a.Id == SpecialtyAccessId && a.UserId == userId && a.IsActive);

            if (access == null)
            {
                TempData["err"] = "No tiene acceso a esa especialidad/periodo.";
                return RedirectToAction("UploadSubmission");
            }

            if (access.DeadlineUtc.HasValue && DateTime.UtcNow > access.DeadlineUtc.Value)
            {
                TempData["err"] = "La fecha límite ha vencido. No se puede subir la entrega.";
                LogActivity("Upload", "Document", null, "Entrega fuera de fecha", false);
                return RedirectToAction("UploadSubmission");
            }

            EnsureDir(SUBMISSIONS_DIR);
            var originalName = Path.GetFileName(file.FileName);
            var safeName = MakeSafeFileName(originalName);
            var uniqueName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{safeName}";

            var userFolder = $"{VirtualPathUtility.ToAbsolute(SUBMISSIONS_DIR).TrimEnd('/')}/{userId}";
            EnsureDir(userFolder);

            var relPath = $"{userFolder}/{uniqueName}";
            var absPath = Server.MapPath(relPath);
            file.SaveAs(absPath);

            var doc = new Document
            {
                Type = 2,
                OwnerUserId = userId,
                SpecialtyId = access.SpecialtyId,
                TermId = access.TermId,
                FileName = originalName,
                StoredPath = relPath,
                FileSizeBytes = file.ContentLength,
                UploadedAtUtc = DateTime.UtcNow,
                PriceCRC = null,
                IsActive = true
            };

            _db.Documents.Add(doc);
            _db.SaveChanges();

            LogActivity("Upload", "Document", doc.Id.ToString(), $"Entrega {originalName}", true);

            TempData["ok"] = "Entrega subida correctamente.";
            return RedirectToAction("Index", "Home");
        }

        // =====================================================
        // HELPERS
        // =====================================================
        private void PopulateEditSelects(int? specialtyId, int? termId)
        {
            ViewBag.SpecialtyId = new SelectList(_db.Specialties.OrderBy(s => s.Name), "Id", "Name", specialtyId);

            var terms = _db.Terms
                .OrderByDescending(t => t.Year).ThenBy(t => t.OrderInYear)
                .ToList();

            var termSelectItems = terms.Select(t => new SelectListItem
            {
                Value = t.Id.ToString(),
                Text = t.Year + " - " + t.Label,
                Selected = termId.HasValue && t.Id == termId.Value
            }).ToList();

            ViewBag.TermId = termSelectItems;
        }

        private bool IsPdf(HttpPostedFileBase file)
        {
            if (file == null) return false;
            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant();
            return ext == ".pdf";
        }

        private void EnsureDir(string virtualPath)
        {
            var abs = MapPathSafe(virtualPath);
            if (!Directory.Exists(abs))
                Directory.CreateDirectory(abs);
        }

        private string MakeSafeFileName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name;
        }

        private string MapPathSafe(string storedPath)
        {
            var path = storedPath.StartsWith("~")
                ? storedPath
                : (storedPath.StartsWith("/") ? "~" + storedPath : "~/" + storedPath);
            return Server.MapPath(path);
        }

        // Registra una actividad en la bitácora del sistema (tolerante a fallos).
        private void LogActivity(string action, string entity, string entityId, string info, bool success)
        {
            try
            {
                var log = new ActivityLog
                {
                    UserId = User?.Identity?.GetUserId(),
                    Action = action,
                    Entity = entity,
                    EntityId = entityId,
                    Info = info,
                    Ip = Request?.UserHostAddress,
                    UserAgent = Request?.UserAgent,
                    Success = success,
                    CreatedAtUtc = DateTime.UtcNow
                };
                _db.ActivityLogs.Add(log);
                _db.SaveChanges();
            }
            catch
            {
                // Intencional: se ignoran errores de logging.
            }
        }

        // =====================================================
        // LIBERAR RECURSOS
        // =====================================================
        // Libera correctamente el contexto de base de datos al cerrar el controlador.
        protected override void Dispose(bool disposing)
        {
            if (disposing) _db.Dispose();
            base.Dispose(disposing);
        }
    }

    // =========================================================
    // VIEWMODELS
    // =========================================================
    public class DocumentListViewModel
    {
        public int Id { get; set; }
        public string FileName { get; set; }
        public string SpecialtyName { get; set; }
        public string TermLabel { get; set; }
        public decimal? PriceCRC { get; set; }
        public long FileSizeBytes { get; set; }
        public DateTime UploadedAtUtc { get; set; }
        public bool IsActive { get; set; }
        public int SpecialtyId { get; set; }
        public int TermId { get; set; }
    }
}