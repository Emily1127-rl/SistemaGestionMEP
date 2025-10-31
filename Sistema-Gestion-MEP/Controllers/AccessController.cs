using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using Microsoft.AspNet.Identity;
using Sistema_Gestion_MEP.Models;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador encargado de gestionar los accesos de profesores a especialidades y periodos.
    // Solo puede ser accedido por usuarios con el rol "Coordinador" (salvo acciones específicas de profesor).

    [Authorize(Roles = "Coordinador,Profesor")]
    public class AccessController : Controller
    {
        // Contexto principal de base de datos.
        private readonly ApplicationDbContext db = new ApplicationDbContext();

        // =====================================================
        // LISTADO DE ACCESOS (COORDINADOR)
        // =====================================================
        // Muestra la tabla de accesos otorgados con filtros opcionales por especialidad, periodo y estado.
        // Proyecta a un ViewModel compacto para la vista y prepara los SelectList de filtros.
        // Además, expone en ViewBag el total de registros.
        public ActionResult List(int? specialtyId, int? termId, string status = null)
        {
            var query = db.SpecialtyAccesses.AsQueryable();

            // Filtros opcionales.
            if (specialtyId.HasValue)
                query = query.Where(a => a.SpecialtyId == specialtyId.Value);

            if (termId.HasValue)
                query = query.Where(a => a.TermId == termId.Value);

            // Filtro por estado
            if (!string.IsNullOrEmpty(status))
            {
                if (status == "active")
                {
                    query = query.Where(a => a.IsActive);
                }
                else if (status == "inactive")
                {
                    query = query.Where(a => !a.IsActive);
                }
            }

            // Proyección al ViewModel para listado.
            var accesos = query
                .Select(a => new AccessListViewModel
                {
                    Id = a.Id,
                    Profesor = a.User.Email,
                    Especialidad = a.Specialty.Name,
                    Periodo = a.Term.Label + " " + a.Term.Year,
                    FechaAcceso = a.AccessGrantedUtc,
                    FechaLimite = a.DeadlineUtc,
                    SpecialtyId = a.SpecialtyId,
                    TermId = a.TermId,
                    IsActive = a.IsActive
                })
                .OrderByDescending(a => a.FechaAcceso)
                .ToList();

            // Fuente para filtro de especialidades.
            ViewBag.SpecialtyId = new SelectList(db.Specialties.Where(s => s.IsActive).OrderBy(s => s.Name), "Id", "Name", specialtyId);

            // Fuente para filtro de periodos (Año - Etiqueta).
            var terms = db.Terms
                .OrderByDescending(t => t.Year).ThenBy(t => t.OrderInYear)
                .ToList();

            var termSelectItems = terms.Select(t => new SelectListItem
            {
                Value = t.Id.ToString(),
                Text = t.Year + " - " + t.Label,
                Selected = termId.HasValue && t.Id == termId.Value
            }).ToList();

            ViewBag.TermId = termSelectItems;

            // Total de registros.
            ViewBag.Total = accesos.Count;
            ViewBag.StatusFilter = status;

            return View(accesos);
        }

        // =====================================================
        // CREAR ACCESO (COORDINADOR) - GET
        // =====================================================
        // Muestra el formulario de creación de acceso y carga los combos necesarios.
        public ActionResult Create()
        {
            PopulateSelects();
            return View(new SpecialtyAccess { IsActive = true });
        }

        // =====================================================
        // CREAR ACCESO (COORDINADOR) - POST
        // =====================================================
        // Procesa la creación de un acceso (UserId + SpecialtyId + TermId).
        // Valida el modelo y evita duplicados. En éxito, guarda y redirige al listado.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Create(SpecialtyAccess model)
        {
            if (!ModelState.IsValid)
            {
                PopulateSelects(model.UserId, model.SpecialtyId, model.TermId);
                return View(model);
            }

            // VALIDACIÓN DE REGLA DE NEGOCIO: Fecha límite no puede ser antes del fin del periodo
            if (model.DeadlineUtc.HasValue)
            {
                var term = db.Terms.Find(model.TermId);
                if (term != null && term.EndDate.HasValue)
                {
                    // Convertir DeadlineUtc a fecha sin hora para comparación justa
                    var deadlineDate = model.DeadlineUtc.Value.Date;
                    var termEndDate = term.EndDate.Value.Date;

                    if (deadlineDate < termEndDate)
                    {
                        ModelState.AddModelError("DeadlineUtc",
                            $"La fecha límite no puede ser anterior a la fecha de finalización del periodo ({termEndDate:dd/MM/yyyy}). " +
                            $"El periodo seleccionado finaliza el {termEndDate:dd/MM/yyyy}.");
                        PopulateSelects(model.UserId, model.SpecialtyId, model.TermId);
                        return View(model);
                    }
                }
            }

            // Evitar duplicados de acceso.
            bool exists = db.SpecialtyAccesses.Any(a =>
                a.UserId == model.UserId &&
                a.SpecialtyId == model.SpecialtyId &&
                a.TermId == model.TermId);

            if (exists)
            {
                ModelState.AddModelError("", "Ya existe un acceso para ese profesor en esa especialidad y periodo.");
                PopulateSelects(model.UserId, model.SpecialtyId, model.TermId);
                return View(model);
            }

            // Registrar fecha de otorgamiento y persistir.
            model.AccessGrantedUtc = DateTime.UtcNow;
            db.SpecialtyAccesses.Add(model);
            db.SaveChanges();

            TempData["ok"] = "Acceso creado correctamente. El profesor podrá visualizar documentos gratuitos y de pago.";
            return RedirectToAction("List");
        }

        // =====================================================
        // EDITAR ACCESO (COORDINADOR) - GET
        // =====================================================
        // Muestra el formulario para editar un acceso existente.
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return HttpNotFound();
            }

            var access = db.SpecialtyAccesses
                .Include("User")
                .Include("Specialty")
                .Include("Term")
                .FirstOrDefault(a => a.Id == id);

            if (access == null)
            {
                return HttpNotFound();
            }

            // Debug: Verificar los valores
            System.Diagnostics.Debug.WriteLine($"UserId: {access.UserId}");
            System.Diagnostics.Debug.WriteLine($"SpecialtyId: {access.SpecialtyId}");
            System.Diagnostics.Debug.WriteLine($"TermId: {access.TermId}");

            // Cargar los SelectList con los valores actuales seleccionados
            PopulateSelects(access.UserId, access.SpecialtyId, access.TermId);

            // Pasar el modelo a la vista
            return View("Create", access);
        }

        // =====================================================
        // EDITAR ACCESO (COORDINADOR) - POST
        // =====================================================
        // Procesa la actualización de un acceso existente.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Edit(SpecialtyAccess model)
        {
            if (!ModelState.IsValid)
            {
                PopulateSelects(model.UserId, model.SpecialtyId, model.TermId);
                return View("Create", model);
            }

            var access = db.SpecialtyAccesses.Find(model.Id);
            if (access == null)
            {
                return HttpNotFound();
            }

            // VALIDACIÓN DE REGLA DE NEGOCIO: Fecha límite no puede ser antes del fin del periodo
            if (model.DeadlineUtc.HasValue)
            {
                var term = db.Terms.Find(model.TermId);
                if (term != null && term.EndDate.HasValue)
                {
                    var deadlineDate = model.DeadlineUtc.Value.Date;
                    var termEndDate = term.EndDate.Value.Date;

                    if (deadlineDate < termEndDate)
                    {
                        ModelState.AddModelError("DeadlineUtc",
                            $"La fecha límite no puede ser anterior a la fecha de finalización del periodo ({termEndDate:dd/MM/yyyy}).");
                        PopulateSelects(model.UserId, model.SpecialtyId, model.TermId);
                        return View("Create", model);
                    }
                }
            }

            // Verificar si existe otro acceso con la misma combinación (excluyendo el actual)
            bool exists = db.SpecialtyAccesses.Any(a =>
                a.UserId == model.UserId &&
                a.SpecialtyId == model.SpecialtyId &&
                a.TermId == model.TermId &&
                a.Id != model.Id);

            if (exists)
            {
                ModelState.AddModelError("", "Ya existe otro acceso para ese profesor en esa especialidad y periodo.");
                PopulateSelects(model.UserId, model.SpecialtyId, model.TermId);
                return View("Create", model);
            }

            // Actualizar los datos
            access.UserId = model.UserId;
            access.SpecialtyId = model.SpecialtyId;
            access.TermId = model.TermId;
            access.DeadlineUtc = model.DeadlineUtc;
            access.IsActive = model.IsActive;

            db.SaveChanges();

            TempData["ok"] = "Acceso actualizado correctamente.";
            return RedirectToAction("List");
        }

        // =====================================================
        // ELIMINAR ACCESO - POST
        // =====================================================
        // Elimina un acceso si ha vencido o no tiene fecha límite.
        // Elimina en cascada los documentos asociados.
        [HttpPost, ValidateAntiForgeryToken]
        public JsonResult Delete(int id)
        {
            try
            {
                var access = db.SpecialtyAccesses.Find(id);
                if (access == null)
                {
                    return Json(new { success = false, message = "Acceso no encontrado." });
                }

                // Verificar si el acceso tiene fecha límite y no ha vencido
                if (access.DeadlineUtc.HasValue)
                {
                    var now = DateTime.UtcNow.Date;
                    var deadline = access.DeadlineUtc.Value.Date;

                    if (deadline >= now)
                    {
                        return Json(new
                        {
                            success = false,
                            message = "No se puede eliminar el acceso porque aún no ha vencido. La fecha límite es " +
                                      deadline.ToString("dd/MM/yyyy") + ". Por razones de trazabilidad, solo se pueden eliminar accesos vencidos o sin fecha límite."
                        });
                    }
                }

                // Obtener documentos asociados a esta especialidad y periodo
                var documentsToDelete = db.Documents
                    .Where(d => d.Type == 1 && d.SpecialtyId == access.SpecialtyId && d.TermId == access.TermId)
                    .ToList();

                int documentsDeleted = 0;
                int documentsUnlinked = 0;

                foreach (var doc in documentsToDelete)
                {
                    // Verificar si el documento tiene pagos asociados
                    var hasPayments = db.PaymentSimulations.Any(p => p.DocumentId == doc.Id);

                    if (hasPayments)
                    {
                        // Si tiene pagos, solo desvincularlo (poner DocumentId en null)
                        var payments = db.PaymentSimulations.Where(p => p.DocumentId == doc.Id).ToList();
                        foreach (var payment in payments)
                        {
                            payment.DocumentId = null;
                            // Mantener DocumentName para referencia histórica
                        }
                        documentsUnlinked++;
                    }

                    // Eliminar items del carrito asociados al documento
                    var cartItems = db.CartItems.Where(c => c.DocumentId == doc.Id).ToList();
                    db.CartItems.RemoveRange(cartItems);

                    // Eliminar el documento físicamente
                    db.Documents.Remove(doc);
                    documentsDeleted++;
                }

                // Eliminar el acceso
                db.SpecialtyAccesses.Remove(access);
                db.SaveChanges();

                var message = "El acceso ha sido eliminado correctamente.";
                if (documentsDeleted > 0 || documentsUnlinked > 0)
                {
                    message += $" Se eliminaron {documentsDeleted} documento(s)";
                    if (documentsUnlinked > 0)
                    {
                        message += $" y se desvincularon {documentsUnlinked} documento(s) con pagos registrados (mantienen historial de compras)";
                    }
                    message += ".";
                }

                return Json(new { success = true, message = message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al eliminar el acceso: " + ex.Message });
            }
        }

        // =====================================================
        // ACTIVAR/DESACTIVAR ACCESO - POST
        // =====================================================
        // Cambia el estado activo/inactivo de un acceso.
        [HttpPost, ValidateAntiForgeryToken]
        public JsonResult ToggleStatus(int id)
        {
            try
            {
                var access = db.SpecialtyAccesses.Find(id);
                if (access == null)
                {
                    return Json(new { success = false, message = "Acceso no encontrado." });
                }

                // Cambiar el estado
                access.IsActive = !access.IsActive;
                db.SaveChanges();

                var specialty = db.Specialties.Find(access.SpecialtyId);
                var term = db.Terms.Find(access.TermId);
                var user = db.Users.Find(access.UserId);

                var accessName = $"{user?.Email ?? "Usuario"} - {specialty?.Name ?? "Especialidad"} - {term?.Label ?? "Periodo"}";
                var action = access.IsActive ? "activado" : "desactivado";

                return Json(new
                {
                    success = true,
                    message = $"El acceso '{accessName}' ha sido {action} correctamente.",
                    isActive = access.IsActive
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al cambiar el estado: " + ex.Message });
            }
        }

        // =====================================================
        // OBTENER FECHA FIN DE PERIODO - JSON
        // =====================================================
        // Endpoint para obtener la fecha de finalización de un periodo
        [HttpGet]
        public JsonResult GetTermEndDate(int termId)
        {
            try
            {
                var term = db.Terms.Find(termId);
                if (term == null)
                {
                    return Json(new { success = false, message = "Periodo no encontrado" }, JsonRequestBehavior.AllowGet);
                }

                if (!term.EndDate.HasValue)
                {
                    return Json(new { success = true, hasEndDate = false }, JsonRequestBehavior.AllowGet);
                }

                return Json(new
                {
                    success = true,
                    hasEndDate = true,
                    endDate = term.EndDate.Value.ToString("yyyy-MM-dd"),
                    endDateFormatted = term.EndDate.Value.ToString("dd/MM/yyyy")
                }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message }, JsonRequestBehavior.AllowGet);
            }
        }

        [Authorize(Roles = "Profesor")]
        public ActionResult MyAccess()
        {
            var userId = User.Identity.GetUserId();
            // inicio del día UTC (00:00) para que el "hoy" sea inclusivo
            var todayUtc = DateTime.UtcNow.Date;

            // Accesos del profesor (solo activos y no vencidos).
            var accesses = db.SpecialtyAccesses
                .Where(a => a.UserId == userId &&
                            a.IsActive &&
                            (!a.DeadlineUtc.HasValue || a.DeadlineUtc.Value >= todayUtc))
                .Select(a => new AccessWithDocumentsViewModel
                {
                    AccessId = a.Id,
                    SpecialtyName = a.Specialty.Name,
                    TermLabel = a.Term.Label,
                    TermYear = a.Term.Year,
                    SpecialtyId = a.SpecialtyId,
                    TermId = a.TermId,
                    DeadlineUtc = a.DeadlineUtc
                })
                .ToList();

            // Documentos disponibles por acceso (catálogo: Type == 1, IsActive == true).
            foreach (var access in accesses)
            {
                var documents = db.Documents
                    .Where(d => d.Type == 1 &&
                                d.IsActive == true &&
                                d.SpecialtyId == access.SpecialtyId &&
                                d.TermId == access.TermId)
                    .Select(d => new DocumentViewModel
                    {
                        Id = d.Id,
                        FileName = d.FileName,
                        PriceCRC = d.PriceCRC,
                        FileSizeBytes = d.FileSizeBytes,
                        UploadedAtUtc = d.UploadedAtUtc,
                        SpecialtyId = d.SpecialtyId.Value,
                        TermId = d.TermId.Value,

                        // Ya pagado por el usuario.
                        IsPaid = db.PaymentSimulations.Any(p =>
                            p.UserId == userId &&
                            p.DocumentId == d.Id &&
                            p.PaymentType == "Document" &&
                            p.Status == "Paid"),

                        // En carrito del usuario.
                        InCart = db.CartItems.Any(c => c.UserId == userId && c.DocumentId == d.Id)
                    })
                    .OrderByDescending(d => d.UploadedAtUtc)
                    .ToList();

                access.Documents = documents;
            }

            var viewModel = new MyAccessViewModel
            {
                Accesses = accesses.OrderBy(a => a.SpecialtyName).ToList()
            };

            LogActivity(
                "View",
                "MyAccess",
                userId,
                $"Visualizo {accesses.Count} accesos con {accesses.Sum(a => a.Documents.Count)} documentos",
                true
            );

            return View(viewModel);
        }

        // =====================================================
        // REGISTRO DE APERTURA DE ACCESO (PROFESOR) - JSON
        // =====================================================
        // Registra en la bitácora cuando el profesor abre un acceso específico.
        // Valida pertenencia del acceso al usuario autenticado.
        [AllowAnonymous]
        [Authorize(Roles = "Profesor")]
        [HttpPost]
        public JsonResult LogAccessOpen(int accessId)
        {
            try
            {
                var userId = User.Identity.GetUserId();
                var access = db.SpecialtyAccesses.FirstOrDefault(a => a.Id == accessId && a.UserId == userId);

                if (access == null)
                {
                    return Json(new { success = false, message = "Acceso no encontrado" });
                }

                var specialty = db.Specialties.Find(access.SpecialtyId);
                var term = db.Terms.Find(access.TermId);

                var info = $"Abrio acceso: {specialty?.Name ?? "N/A"} - {term?.Label ?? "N/A"} {term?.Year ?? 0}";
                LogActivity("Open", "Access", accessId.ToString(), info, true);

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // =====================================================
        // AGREGAR DOCUMENTO AL CARRITO (PROFESOR) - JSON
        // =====================================================
        // Agrega un documento de catálogo (Type == 1) al carrito del profesor.
        // Valida acceso (especialidad/periodo), evita duplicados y compras previas.
        [AllowAnonymous]
        [Authorize(Roles = "Profesor")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AddToCart(int documentId)
        {
            try
            {
                var userId = User.Identity.GetUserId();

                // Documento debe existir, ser de catálogo (1) y estar activo.
                var document = db.Documents.FirstOrDefault(d => d.Id == documentId && d.Type == 1 && d.IsActive == true);
                if (document == null)
                {
                    return Json(new { success = false, message = "El documento no existe o no está disponible." });
                }

                // Verificar acceso del usuario al documento (especialidad/periodo).
                var hasAccess = db.SpecialtyAccesses.Any(a =>
                    a.UserId == userId &&
                    a.SpecialtyId == document.SpecialtyId &&
                    a.TermId == document.TermId &&
                    a.IsActive);

                if (!hasAccess)
                {
                    return Json(new { success = false, message = "No tiene acceso a este documento." });
                }

                // Evitar compras duplicadas.
                var alreadyPaid = db.PaymentSimulations.Any(p =>
                    p.UserId == userId &&
                    p.DocumentId == documentId &&
                    p.PaymentType == "Document" &&
                    p.Status == "Paid");

                if (alreadyPaid)
                {
                    return Json(new { success = false, message = "Ya ha adquirido este documento." });
                }

                // Evitar duplicados en carrito.
                var alreadyInCart = db.CartItems.Any(c =>
                    c.UserId == userId && c.DocumentId == documentId);

                if (alreadyInCart)
                {
                    return Json(new { success = false, message = "Este documento ya esta en su carrito." });
                }

                // Crear ítem de carrito.
                var cartItem = new CartItem
                {
                    UserId = userId,
                    DocumentId = documentId,
                    AddedAtUtc = DateTime.UtcNow
                };

                db.CartItems.Add(cartItem);
                db.SaveChanges();

                LogActivity("Add", "CartItem", cartItem.Id.ToString(),
                    $"Documento {document.FileName} agregado al carrito", true);

                return Json(new { success = true, message = "Documento agregado al carrito exitosamente." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        // =====================================================
        // HELPERS
        // =====================================================
        // Carga SelectList para el formulario (profesores, especialidades y periodos).
        private void PopulateSelects(string userId = null, int? specialtyId = null, int? termId = null)
        {
            var roleProf = db.Roles.FirstOrDefault(r => r.Name == "Profesor");
            var profesores = roleProf == null
                ? db.Users.OrderBy(u => u.Email).ToList()
                : db.Users.Where(u => u.Roles.Any(ur => ur.RoleId == roleProf.Id)).OrderBy(u => u.Email).ToList();

            // Para creación y edicion: solo mostrar especialidades activas
            var specialties = db.Specialties.Where(s => s.IsActive).OrderBy(s => s.Name).ToList();

            var termItems = db.Terms
                .OrderByDescending(t => t.Year).ThenBy(t => t.OrderInYear)
                .ToList();

            // Crear SelectLists simples - la selección se maneja en la vista
            ViewBag.UserId = new SelectList(profesores, "Id", "Email");
            ViewBag.SpecialtyId = new SelectList(specialties, "Id", "Name");

            // Para términos, crear lista de SelectListItem con formato personalizado
            var termSelectItems = termItems.Select(t => new SelectListItem
            {
                Value = t.Id.ToString(),
                Text = t.Year + " - " + t.Label
            }).ToList();

            ViewBag.TermId = termSelectItems;
        }

        // Registra una actividad del usuario en la bitácora (tolerante a fallos).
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
                db.ActivityLogs.Add(log);
                db.SaveChanges();
            }
            catch
            {
                // Intencional: evitar que errores de logging rompan el flujo principal.
            }
        }

        // =====================================================
        // LIBERAR RECURSOS
        // =====================================================
        // Libera correctamente el contexto de base de datos al cerrar el controlador.
        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }

        // =====================================================
        // OBTENER HISTORIAL DE COMPRAS VÍA AJAX (PROFESOR)
        // =====================================================
        // Devuelve el historial de compras en formato JSON para el modal
        [AllowAnonymous]
        [Authorize(Roles = "Profesor")]
        [HttpGet]
        public JsonResult GetPurchaseHistory()
        {
            try
            {
                var userId = User.Identity.GetUserId();
                var todayUtc = DateTime.UtcNow.Date;

                // Obtener todos los pagos del usuario
                var payments = db.PaymentSimulations
                    .Where(p => p.UserId == userId &&
                                p.PaymentType == "Document" &&
                                p.Status == "Paid")
                    .OrderByDescending(p => p.PaidAtUtc)
                    .ToList();

                var purchases = new List<object>();

                foreach (var payment in payments)
                {
                    bool documentExists = false;
                    bool documentActive = false;
                    bool hasActiveAccess = false;

                    // Si el documento aún existe, verificar su estado y el acceso del usuario
                    if (payment.DocumentId.HasValue)
                    {
                        var document = db.Documents.FirstOrDefault(d => d.Id == payment.DocumentId.Value);
                        if (document != null)
                        {
                            documentExists = true;
                            documentActive = document.IsActive;

                            // Solo verificar acceso si el documento está activo
                            if (documentActive)
                            {
                                // Verificar si el usuario aún tiene acceso activo
                                hasActiveAccess = db.SpecialtyAccesses.Any(a =>
                                    a.UserId == userId &&
                                    a.SpecialtyId == document.SpecialtyId &&
                                    a.TermId == document.TermId &&
                                    a.IsActive &&
                                    (!a.DeadlineUtc.HasValue ||
                                     DbFunctions.TruncateTime(a.DeadlineUtc.Value) >= DbFunctions.TruncateTime(todayUtc)));
                            }
                        }
                    }

                    purchases.Add(new
                    {
                        PaymentId = payment.Id,
                        DocumentId = payment.DocumentId,
                        DocumentName = payment.DocumentName,
                        AmountCRC = payment.AmountCRC,
                        PaidAtUtc = payment.PaidAtUtc.HasValue ? payment.PaidAtUtc.Value.ToString("o") : null,
                        Reference = payment.Reference,
                        DocumentExists = documentExists,
                        DocumentActive = documentActive,
                        HasActiveAccess = hasActiveAccess
                    });
                }

                // Registrar actividad
                LogActivity("View", "PurchaseHistoryModal", userId,
                    $"Visualizó historial modal de {purchases.Count} compras", true);

                return Json(new { success = true, purchases = purchases }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message }, JsonRequestBehavior.AllowGet);
            }
        }
    }

    // =========================================================
    // VIEWMODELS
    // =========================================================
    // Representa un elemento en el listado de accesos (tabla de coordinador).
    public class AccessListViewModel
    {
        public int Id { get; set; }
        public string Profesor { get; set; }
        public string Especialidad { get; set; }
        public string Periodo { get; set; }
        public DateTime FechaAcceso { get; set; }
        public DateTime? FechaLimite { get; set; }
        public int SpecialtyId { get; set; }
        public int TermId { get; set; }
        public bool IsActive { get; set; }
    }

    // Contenedor para la vista "MyAccess" del profesor.
    public class MyAccessViewModel
    {
        public List<AccessWithDocumentsViewModel> Accesses { get; set; }
    }

    // Acceso del profesor con su lista de documentos disponibles.
    public class AccessWithDocumentsViewModel
    {
        public int AccessId { get; set; }
        public string SpecialtyName { get; set; }
        public string TermLabel { get; set; }
        public int TermYear { get; set; }
        public int SpecialtyId { get; set; }
        public int TermId { get; set; }
        public DateTime? DeadlineUtc { get; set; }
        public List<DocumentViewModel> Documents { get; set; } = new List<DocumentViewModel>();
    }

    // Documento disponible para un acceso (con banderas de pago y carrito).
    public class DocumentViewModel
    {
        public int Id { get; set; }
        public string FileName { get; set; }
        public decimal? PriceCRC { get; set; }
        public long FileSizeBytes { get; set; }
        public DateTime UploadedAtUtc { get; set; }
        public int SpecialtyId { get; set; }
        public int TermId { get; set; }
        public bool IsPaid { get; set; }
        public bool InCart { get; set; }
    }

    // ViewModel para historial de compras
    public class PurchaseHistoryViewModel
    {
        public int PaymentId { get; set; }
        public int? DocumentId { get; set; }
        public string DocumentName { get; set; }
        public decimal? AmountCRC { get; set; }
        public DateTime? PaidAtUtc { get; set; }
        public string Reference { get; set; }
        public bool DocumentExists { get; set; }
        public bool HasActiveAccess { get; set; }
    }
}