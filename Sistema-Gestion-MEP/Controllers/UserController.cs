using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;
using Sistema_Gestion_MEP.Models;

namespace Sistema_Gestion_MEP.Controllers
{
    [Authorize(Roles = "Coordinador")]
    public class UserController : Controller
    {
        private readonly ApplicationDbContext db = new ApplicationDbContext();
        private readonly UserManager<ApplicationUser> userManager;
        private const string UPLOADS_DIR = "~/App_Data/uploads";
        private const long DEFAULT_QUOTA_BYTES = 104857600; // 100 MB

        public UserController()
        {
            var store = new UserStore<ApplicationUser>(db);
            userManager = new UserManager<ApplicationUser>(store);
        }

        // =====================================================
        // LISTADO DE USUARIOS
        // =====================================================
        public ActionResult List(string roleFilter, string statusFilter)
        {
            var users = db.Users.ToList();
            var allRoles = db.Roles.OrderBy(r => r.Name).ToList();

            var userList = users.Select(u => new UserListViewModel
            {
                Id = u.Id,
                Email = u.Email,
                FullName = u.FullName,
                IsActive = !u.LockoutEnabled || (u.LockoutEndDateUtc == null || u.LockoutEndDateUtc <= DateTime.UtcNow),
                Roles = u.Roles.Select(r => db.Roles.FirstOrDefault(role => role.Id == r.RoleId)?.Name ?? "").Where(name => !string.IsNullOrEmpty(name)).ToList(),
                CreatedDate = u.EmailConfirmed ? (DateTime?)null : DateTime.UtcNow,
                LastActivity = db.ActivityLogs
                    .Where(a => a.UserId == u.Id)
                    .OrderByDescending(a => a.CreatedAtUtc)
                    .Select(a => a.CreatedAtUtc)
                    .FirstOrDefault()
            }).ToList();

            if (!string.IsNullOrEmpty(roleFilter))
            {
                userList = userList.Where(u => u.Roles.Contains(roleFilter)).ToList();
            }

            if (!string.IsNullOrEmpty(statusFilter))
            {
                if (statusFilter == "active")
                {
                    userList = userList.Where(u => u.IsActive).ToList();
                }
                else if (statusFilter == "inactive")
                {
                    userList = userList.Where(u => !u.IsActive).ToList();
                }
            }

            userList = userList.OrderBy(u => u.Email).ToList();

            ViewBag.RoleFilter = new SelectList(allRoles, "Name", "Name", roleFilter);
            ViewBag.StatusFilter = statusFilter;
            ViewBag.Total = userList.Count;

            LogActivity("View", "UserList", null, $"Visualizo {userList.Count} usuarios", true);

            return View(userList);
        }

        // =====================================================
        // CREAR USUARIO - GET
        // =====================================================
        public ActionResult Create()
        {
            var model = new UserFormViewModel();
            PopulateRoles();
            return View(model);
        }

        // =====================================================
        // CREAR USUARIO - POST
        // =====================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(UserFormViewModel model)
        {
            if (string.IsNullOrEmpty(model.Password))
            {
                ModelState.AddModelError("Password", "La contrasena es requerida");
            }

            if (!ModelState.IsValid)
            {
                PopulateRoles(model.SelectedRoles);
                return View(model);
            }

            var existingUser = await userManager.FindByEmailAsync(model.Email);
            if (existingUser != null)
            {
                ModelState.AddModelError("Email", "Ya existe un usuario con este correo electronico.");
                PopulateRoles(model.SelectedRoles);
                return View(model);
            }

            var user = new ApplicationUser
            {
                UserName = model.Email,
                Email = model.Email,
                FullName = model.FullName,
                EmailConfirmed = true
            };

            var result = await userManager.CreateAsync(user, model.Password);

            if (result.Succeeded)
            {
                if (model.SelectedRoles != null && model.SelectedRoles.Any())
                {
                    foreach (var roleId in model.SelectedRoles)
                    {
                        var role = db.Roles.Find(roleId);
                        if (role != null)
                        {
                            await userManager.AddToRoleAsync(user.Id, role.Name);
                        }
                    }
                }

                LogActivity("Create", "User", user.Id, $"Usuario creado: {user.Email}", true);

                try
                {
                    var creationLog = new ActivityLog
                    {
                        UserId = user.Id,
                        Action = "Cuenta Creada",
                        Entity = "Usuario",
                        EntityId = user.Id,
                        Info = $"Cuenta creada por el coordinador {User.Identity.Name}",
                        Ip = Request?.UserHostAddress,
                        UserAgent = Request?.UserAgent,
                        Success = true,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    db.ActivityLogs.Add(creationLog);
                    db.SaveChanges();
                }
                catch { }

                TempData["ok"] = "Usuario creado correctamente.";
                return RedirectToAction("List");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError("", error);
            }

            PopulateRoles(model.SelectedRoles);
            return View(model);
        }

        // =====================================================
        // EDITAR USUARIO - GET
        // =====================================================
        public async Task<ActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return HttpNotFound();
            }

            var user = await userManager.FindByIdAsync(id);
            if (user == null)
            {
                return HttpNotFound();
            }

            var userRoles = await userManager.GetRolesAsync(id);
            var allRoles = db.Roles.ToList();

            var model = new UserFormViewModel
            {
                Id = user.Id,
                Email = user.Email,
                FullName = user.FullName,
                IsActive = !user.LockoutEnabled || (user.LockoutEndDateUtc == null || user.LockoutEndDateUtc <= DateTime.UtcNow),
                SelectedRoles = allRoles.Where(r => userRoles.Contains(r.Name)).Select(r => r.Id).ToList()
            };

            PopulateRoles(model.SelectedRoles);
            return View("Create", model);
        }

        // =====================================================
        // EDITAR USUARIO - POST
        // =====================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(UserFormViewModel model)
        {
            if (string.IsNullOrEmpty(model.NewPassword))
            {
                ModelState.Remove("NewPassword");
                ModelState.Remove("ConfirmPassword");
            }

            if (!ModelState.IsValid)
            {
                PopulateRoles(model.SelectedRoles);
                return View("Create", model);
            }

            var user = await userManager.FindByIdAsync(model.Id);
            if (user == null)
            {
                return HttpNotFound();
            }

            user.FullName = model.FullName;

            if (model.IsActive)
            {
                user.LockoutEnabled = false;
                user.LockoutEndDateUtc = null;
            }
            else
            {
                user.LockoutEnabled = true;
                user.LockoutEndDateUtc = DateTime.UtcNow.AddYears(100);
            }

            var updateResult = await userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                foreach (var error in updateResult.Errors)
                {
                    ModelState.AddModelError("", error);
                }
                PopulateRoles(model.SelectedRoles);
                return View("Create", model);
            }

            var currentRoles = await userManager.GetRolesAsync(user.Id);
            var rolesToRemove = currentRoles.ToList();
            var rolesToAdd = new List<string>();

            if (model.SelectedRoles != null)
            {
                foreach (var roleId in model.SelectedRoles)
                {
                    var role = db.Roles.Find(roleId);
                    if (role != null)
                    {
                        if (!currentRoles.Contains(role.Name))
                        {
                            rolesToAdd.Add(role.Name);
                        }
                        else
                        {
                            rolesToRemove.Remove(role.Name);
                        }
                    }
                }
            }

            if (rolesToRemove.Any())
            {
                await userManager.RemoveFromRolesAsync(user.Id, rolesToRemove.ToArray());
            }

            if (rolesToAdd.Any())
            {
                await userManager.AddToRolesAsync(user.Id, rolesToAdd.ToArray());
            }

            if (!string.IsNullOrEmpty(model.NewPassword))
            {
                try
                {
                    var removePasswordResult = await userManager.RemovePasswordAsync(user.Id);
                    if (removePasswordResult.Succeeded)
                    {
                        var addPasswordResult = await userManager.AddPasswordAsync(user.Id, model.NewPassword);
                        if (!addPasswordResult.Succeeded)
                        {
                            foreach (var error in addPasswordResult.Errors)
                            {
                                ModelState.AddModelError("", "Error al cambiar contrasena: " + error);
                            }
                            PopulateRoles(model.SelectedRoles);
                            return View("Create", model);
                        }
                    }
                    else
                    {
                        foreach (var error in removePasswordResult.Errors)
                        {
                            ModelState.AddModelError("", "Error al cambiar contrasena: " + error);
                        }
                        PopulateRoles(model.SelectedRoles);
                        return View("Create", model);
                    }
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", "Error al cambiar contrasena: " + ex.Message);
                    PopulateRoles(model.SelectedRoles);
                    return View("Create", model);
                }
            }

            LogActivity("Update", "User", user.Id, $"Usuario actualizado: {user.Email}", true);

            TempData["ok"] = "Usuario actualizado correctamente.";
            return RedirectToAction("List");
        }

        // =====================================================
        // ACTIVAR/DESACTIVAR USUARIO
        // =====================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<JsonResult> ToggleStatus(string id)
        {
            try
            {
                var user = await userManager.FindByIdAsync(id);
                if (user == null)
                {
                    return Json(new { success = false, message = "Usuario no encontrado." });
                }

                var isCurrentlyActive = !user.LockoutEnabled || (user.LockoutEndDateUtc == null || user.LockoutEndDateUtc <= DateTime.UtcNow);

                if (isCurrentlyActive)
                {
                    user.LockoutEnabled = true;
                    user.LockoutEndDateUtc = DateTime.UtcNow.AddYears(100);
                }
                else
                {
                    user.LockoutEnabled = false;
                    user.LockoutEndDateUtc = null;
                }

                await userManager.UpdateAsync(user);

                var action = isCurrentlyActive ? "desactivado" : "activado";
                LogActivity("ToggleStatus", "User", user.Id, $"Usuario {action}: {user.Email}", true);

                return Json(new { success = true, message = $"Usuario {action} correctamente.", isActive = !isCurrentlyActive });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        // =====================================================
        // ELIMINAR USUARIO CON CASCADA
        // =====================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<JsonResult> Delete(string id)
        {
            try
            {
                var user = await userManager.FindByIdAsync(id);
                if (user == null)
                {
                    return Json(new { success = false, message = "Usuario no encontrado." });
                }

                var email = user.Email;

                var hasPaidPayments = db.PaymentSimulations.Any(p => p.UserId == id && p.Status == "Paid");
                if (hasPaidPayments)
                {
                    return Json(new
                    {
                        success = false,
                        message = "No se puede eliminar el usuario porque ha realizado compras en el sistema. Por razones de auditoría y trazabilidad financiera, los usuarios con historial de pagos no pueden ser eliminados. Considere desactivar la cuenta en su lugar."
                    });
                }

                var accesses = db.SpecialtyAccesses.Where(a => a.UserId == id).ToList();
                if (accesses.Any())
                {
                    db.SpecialtyAccesses.RemoveRange(accesses);
                }

                var payments = db.PaymentSimulations.Where(p => p.UserId == id).ToList();
                if (payments.Any())
                {
                    db.PaymentSimulations.RemoveRange(payments);
                }

                var cartItems = db.CartItems.Where(c => c.UserId == id).ToList();
                if (cartItems.Any())
                {
                    db.CartItems.RemoveRange(cartItems);
                }

                var userDocuments = db.Documents.Where(d => d.OwnerUserId == id && d.Type == 3).ToList();
                if (userDocuments.Any())
                {
                    db.Documents.RemoveRange(userDocuments);
                }

                var folders = db.UserFolders.Where(f => f.UserId == id).ToList();
                if (folders.Any())
                {
                    db.UserFolders.RemoveRange(folders);
                }

                var storageQuota = db.UserStorageQuotas.FirstOrDefault(q => q.UserId == id);
                if (storageQuota != null)
                {
                    db.UserStorageQuotas.Remove(storageQuota);
                }

                var activityLogs = db.ActivityLogs.Where(a => a.UserId == id).ToList();
                if (activityLogs.Any())
                {
                    db.ActivityLogs.RemoveRange(activityLogs);
                }

                db.SaveChanges();

                var result = await userManager.DeleteAsync(user);

                if (result.Succeeded)
                {
                    LogActivity("Delete", "User", id, $"Usuario eliminado en cascada: {email}", true);
                    return Json(new { success = true, message = "Usuario y todos sus datos relacionados eliminados correctamente." });
                }

                return Json(new { success = false, message = "Error al eliminar el usuario: " + string.Join(", ", result.Errors) });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al eliminar el usuario: " + ex.Message });
            }
        }

        // =====================================================
        // OBTENER ACTIVIDAD DE USUARIO
        // =====================================================
        [HttpGet]
        public JsonResult GetUserActivity(string userId, int page = 1, int pageSize = 20)
        {
            try
            {
                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "Usuario no especificado" }, JsonRequestBehavior.AllowGet);
                }

                if (page < 1) page = 1;
                if (pageSize < 1 || pageSize > 100) pageSize = 20;

                var total = db.ActivityLogs.Where(a => a.UserId == userId).Count();

                var activities = db.ActivityLogs
                    .Where(a => a.UserId == userId)
                    .OrderByDescending(a => a.CreatedAtUtc)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(a => new
                    {
                        a.Id,
                        a.Action,
                        a.Entity,
                        a.EntityId,
                        a.Info,
                        a.Ip,
                        a.Success,
                        a.CreatedAtUtc
                    })
                    .ToList()
                    .Select(a => new
                    {
                        a.Id,
                        a.Action,
                        a.Entity,
                        a.EntityId,
                        a.Info,
                        a.Ip,
                        a.Success,
                        CreatedAt = a.CreatedAtUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ")
                    })
                    .ToList();

                var totalPages = (int)Math.Ceiling(total / (double)pageSize);

                return Json(new
                {
                    success = true,
                    data = activities,
                    total = total,
                    page = page,
                    pageSize = pageSize,
                    totalPages = totalPages
                }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error en GetUserActivity: {ex.Message}");
                return Json(new { success = false, message = "Error al cargar actividades: " + ex.Message }, JsonRequestBehavior.AllowGet);
            }
        }

        // =====================================================
        // ALMACENAMIENTO DEL USUARIO - OBTENER DATOS (CORREGIDO)
        // =====================================================
        [HttpGet]
        public JsonResult GetUserStorage(string userId, int? folderId)
        {
            try
            {
                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "Usuario no especificado" }, JsonRequestBehavior.AllowGet);
                }

                var user = db.Users.FirstOrDefault(u => u.Id == userId);
                if (user == null)
                {
                    return Json(new { success = false, message = "Usuario no encontrado" }, JsonRequestBehavior.AllowGet);
                }

                var quota = db.UserStorageQuotas.FirstOrDefault(q => q.UserId == userId);
                if (quota == null)
                {
                    quota = new UserStorageQuota
                    {
                        UserId = userId,
                        MaxStorageBytes = DEFAULT_QUOTA_BYTES,
                        CurrentUsageBytes = CalculateUserStorage(userId),
                        LastUpdatedUtc = DateTime.UtcNow
                    };
                    db.UserStorageQuotas.Add(quota);
                    db.SaveChanges();
                }

                // CORRECCIÓN: Materializar primero con ToList(), luego formatear fechas
                var folders = db.UserFolders
                    .Where(f => f.UserId == userId && f.ParentFolderId == folderId)
                    .OrderBy(f => f.FolderName)
                    .Select(f => new
                    {
                        f.Id,
                        f.FolderName,
                        f.CreatedAtUtc,
                        FileCount = db.Documents.Count(d => d.UserFolderId == f.Id && d.OwnerUserId == userId)
                    })
                    .ToList() // Materializar primero
                    .Select(f => new
                    {
                        f.Id,
                        f.FolderName,
                        CreatedAtUtc = f.CreatedAtUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"), // Formatear después
                        f.FileCount
                    })
                    .ToList();

                // CORRECCIÓN: Materializar primero con ToList(), luego formatear fechas
                var documents = db.Documents
                    .Where(d => d.OwnerUserId == userId && d.UserFolderId == folderId && d.Type == 3)
                    .OrderByDescending(d => d.UploadedAtUtc)
                    .Select(d => new
                    {
                        d.Id,
                        d.FileName,
                        d.FileSizeBytes,
                        d.UploadedAtUtc
                    })
                    .ToList() // Materializar primero
                    .Select(d => new
                    {
                        d.Id,
                        d.FileName,
                        d.FileSizeBytes,
                        UploadedAtUtc = d.UploadedAtUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") // Formatear después
                    })
                    .ToList();

                var breadcrumb = new List<object>();
                if (folderId.HasValue)
                {
                    breadcrumb = BuildBreadcrumbJson(folderId.Value, userId);
                }

                var usagePercentage = quota.MaxStorageBytes > 0
                    ? (int)((quota.CurrentUsageBytes * 100) / quota.MaxStorageBytes)
                    : 0;

                LogActivity("View", "UserStorage", userId, $"Coordinador accedió al almacenamiento de {user.Email}", true);

                return Json(new
                {
                    success = true,
                    userEmail = user.Email,
                    currentFolderId = folderId,
                    maxStorageBytes = quota.MaxStorageBytes,
                    currentUsageBytes = quota.CurrentUsageBytes,
                    usagePercentage = usagePercentage,
                    folders = folders,
                    documents = documents,
                    breadcrumb = breadcrumb
                }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error al cargar almacenamiento: " + ex.Message }, JsonRequestBehavior.AllowGet);
            }
        }

        // =====================================================
        // DESCARGAR DOCUMENTO DEL USUARIO
        // =====================================================
        public ActionResult DownloadUserDocument(string userId, int documentId)
        {
            var doc = db.Documents.FirstOrDefault(d =>
                d.Id == documentId &&
                d.OwnerUserId == userId &&
                d.Type == 3);

            if (doc == null)
            {
                TempData["err"] = "Documento no encontrado.";
                return RedirectToAction("List");
            }

            var physical = Server.MapPath(doc.StoredPath);
            if (!System.IO.File.Exists(physical))
            {
                TempData["err"] = "El archivo físico no existe en el servidor.";
                return RedirectToAction("List");
            }

            LogActivity("Download", "Document", doc.Id.ToString(),
                $"Coordinador descargó documento de usuario: {doc.FileName}", true);

            return File(physical, "application/pdf", doc.FileName);
        }

        // =====================================================
        // VISTA PREVIA DE DOCUMENTO DEL USUARIO
        // =====================================================
        public ActionResult PreviewUserDocument(string userId, int documentId)
        {
            var doc = db.Documents.FirstOrDefault(d =>
                d.Id == documentId &&
                d.OwnerUserId == userId &&
                d.Type == 3);

            if (doc == null)
                return HttpNotFound();

            ViewBag.DocumentId = documentId;
            ViewBag.DocumentName = doc.FileName;
            ViewBag.UserId = userId;
            ViewBag.IsCoordinatorView = true;

            LogActivity("Preview", "Document", doc.Id.ToString(),
                $"Coordinador previsualizó documento de usuario: {doc.FileName}", true);

            return View("~/Views/Storage/PreviewPersonal.cshtml");
        }

        // =====================================================
        // OBTENER DATOS PDF PARA VISTA PREVIA
        // =====================================================
        public ActionResult GetUserPdfData(string userId, int documentId)
        {
            var doc = db.Documents.FirstOrDefault(d =>
                d.Id == documentId &&
                d.OwnerUserId == userId &&
                d.Type == 3);

            if (doc == null)
                return HttpNotFound();

            var physical = Server.MapPath(doc.StoredPath);
            if (!System.IO.File.Exists(physical))
                return HttpNotFound();

            return File(physical, "application/pdf");
        }

        // =====================================================
        // HELPERS
        // =====================================================
        private void PopulateRoles(List<string> selectedRoles = null)
        {
            var roles = db.Roles.OrderBy(r => r.Name).ToList();
            ViewBag.Roles = roles.Select(r => new SelectListItem
            {
                Value = r.Id,
                Text = r.Name,
                Selected = selectedRoles != null && selectedRoles.Contains(r.Id)
            }).ToList();
        }

        private long CalculateUserStorage(string userId)
        {
            return db.Documents
                .Where(d => d.OwnerUserId == userId && d.Type == 3)
                .Sum(d => (long?)d.FileSizeBytes) ?? 0;
        }

        private long CalculateFolderSize(int folderId, string userId)
        {
            long totalSize = 0;

            totalSize += db.Documents
                .Where(d => d.UserFolderId == folderId && d.OwnerUserId == userId && d.Type == 3)
                .Sum(d => (long?)d.FileSizeBytes) ?? 0;

            var subfolders = db.UserFolders
                .Where(f => f.ParentFolderId == folderId && f.UserId == userId)
                .Select(f => f.Id)
                .ToList();

            foreach (var subfolderId in subfolders)
            {
                totalSize += CalculateFolderSize(subfolderId, userId);
            }

            return totalSize;
        }

        private void DeleteFolderRecursive(int folderId, string userId)
        {
            var subfolders = db.UserFolders
                .Where(f => f.ParentFolderId == folderId && f.UserId == userId)
                .ToList();

            foreach (var subfolder in subfolders)
            {
                DeleteFolderRecursive(subfolder.Id, userId);
            }

            var documents = db.Documents
                .Where(d => d.UserFolderId == folderId && d.OwnerUserId == userId && d.Type == 3)
                .ToList();

            foreach (var doc in documents)
            {
                var physicalPath = Server.MapPath(doc.StoredPath);
                if (System.IO.File.Exists(physicalPath))
                {
                    try
                    {
                        System.IO.File.Delete(physicalPath);
                    }
                    catch { }
                }
                db.Documents.Remove(doc);
            }

            var folder = db.UserFolders.FirstOrDefault(f => f.Id == folderId && f.UserId == userId);
            if (folder != null)
            {
                db.UserFolders.Remove(folder);
            }
        }

        private List<object> BuildBreadcrumbJson(int folderId, string userId)
        {
            var breadcrumb = new List<object>();
            var currentFolder = db.UserFolders.FirstOrDefault(f => f.Id == folderId && f.UserId == userId);

            while (currentFolder != null)
            {
                breadcrumb.Insert(0, new
                {
                    folderId = currentFolder.Id,
                    folderName = currentFolder.FolderName
                });

                if (currentFolder.ParentFolderId.HasValue)
                {
                    currentFolder = db.UserFolders.FirstOrDefault(f => f.Id == currentFolder.ParentFolderId.Value);
                }
                else
                {
                    currentFolder = null;
                }
            }

            return breadcrumb;
        }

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
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                userManager?.Dispose();
                db?.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // =========================================================
    // VIEWMODELS
    // =========================================================
    public class UserListViewModel
    {
        public string Id { get; set; }
        public string Email { get; set; }
        public string FullName { get; set; }
        public bool IsActive { get; set; }
        public List<string> Roles { get; set; }
        public DateTime? CreatedDate { get; set; }
        public DateTime? LastActivity { get; set; }
    }

    public class UserFormViewModel : IValidatableObject
    {
        public string Id { get; set; }

        [Required(ErrorMessage = "El correo electronico es requerido")]
        [EmailAddress(ErrorMessage = "Formato de correo invalido")]
        public string Email { get; set; }

        [Required(ErrorMessage = "El nombre completo es requerido")]
        public string FullName { get; set; }

        [StringLength(100, ErrorMessage = "La contrasena debe tener al menos {2} caracteres", MinimumLength = 6)]
        public string Password { get; set; }

        [StringLength(100, ErrorMessage = "La contrasena debe tener al menos {2} caracteres", MinimumLength = 6)]
        public string NewPassword { get; set; }

        public string ConfirmPassword { get; set; }

        public bool IsActive { get; set; } = true;

        public List<string> SelectedRoles { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrEmpty(Id) && string.IsNullOrEmpty(Password))
            {
                yield return new ValidationResult("La contrasena es requerida", new[] { "Password" });
            }

            if (!string.IsNullOrEmpty(Password) && Password != ConfirmPassword)
            {
                yield return new ValidationResult("Las contrasenas no coinciden", new[] { "ConfirmPassword" });
            }

            if (!string.IsNullOrEmpty(NewPassword) && NewPassword != ConfirmPassword)
            {
                yield return new ValidationResult("Las contrasenas no coinciden", new[] { "ConfirmPassword" });
            }
        }
    }
}