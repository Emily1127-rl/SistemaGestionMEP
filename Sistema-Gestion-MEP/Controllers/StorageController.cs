using System;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using Microsoft.AspNet.Identity;
using Sistema_Gestion_MEP.Models;
using System.Collections.Generic;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador encargado de la gestión del almacenamiento personal de cada profesor.
    // Permite navegar carpetas, subir/descargar/visualizar PDFs y administrar cuota de espacio.
    // Solo puede ser accedido por usuarios con el rol "Profesor".
    [Authorize(Roles = "Coordinador,Profesor")]
    public class StorageController : Controller
    {
        // Contexto principal de base de datos.
        private readonly ApplicationDbContext _db = new ApplicationDbContext();

        // Directorio base (virtual) donde se almacenan los archivos de usuario.
        private const string UPLOADS_DIR = "~/App_Data/uploads";

        // Cuota por defecto para cada usuario (100 MB).
        private const long DEFAULT_QUOTA_BYTES = 104857600; // 100 MB

        // =====================================================
        // MI ALMACENAMIENTO (LISTADO/NAVEGACIÓN)
        // =====================================================
        // Muestra la vista principal del almacenamiento personal del usuario.
        // - Calcula/crea la cuota de almacenamiento si no existe.
        // - Lista carpetas e ítems (PDFs personales) dentro de la carpeta actual.
        // - Construye el breadcrumb para navegación si aplica.
        // - Registra la actividad de acceso.
        public ActionResult MyStorage(int? folderId)
        {
            var userId = User.Identity.GetUserId();

            // Obtener o crear la cuota de almacenamiento del usuario.
            var quota = _db.UserStorageQuotas.FirstOrDefault(q => q.UserId == userId);
            if (quota == null)
            {
                quota = new UserStorageQuota
                {
                    UserId = userId,
                    MaxStorageBytes = DEFAULT_QUOTA_BYTES,
                    CurrentUsageBytes = CalculateUserStorage(userId),
                    LastUpdatedUtc = DateTime.UtcNow
                };
                _db.UserStorageQuotas.Add(quota);
                _db.SaveChanges();
            }

            // Construir ViewModel con métricas de uso.
            var viewModel = new MyStorageViewModel
            {
                CurrentFolderId = folderId,
                MaxStorageBytes = quota.MaxStorageBytes,
                CurrentUsageBytes = quota.CurrentUsageBytes,
                UsagePercentage = quota.MaxStorageBytes > 0
                    ? (int)((quota.CurrentUsageBytes * 100) / quota.MaxStorageBytes)
                    : 0
            };

            // Obtener subcarpetas de la carpeta actual (o raíz si es null).
            viewModel.Folders = _db.UserFolders
                .Where(f => f.UserId == userId && f.ParentFolderId == folderId)
                .OrderBy(f => f.FolderName)
                .Select(f => new FolderViewModel
                {
                    Id = f.Id,
                    FolderName = f.FolderName,
                    CreatedAtUtc = f.CreatedAtUtc,
                    FileCount = _db.Documents.Count(d => d.UserFolderId == f.Id && d.OwnerUserId == userId)
                })
                .ToList();

            // Obtener documentos PDF personales dentro de la carpeta actual.
            viewModel.Documents = _db.Documents
                .Where(d => d.OwnerUserId == userId && d.UserFolderId == folderId && d.Type == 3)
                .OrderByDescending(d => d.UploadedAtUtc)
                .Select(d => new StorageDocumentViewModel
                {
                    Id = d.Id,
                    FileName = d.FileName,
                    FileSizeBytes = d.FileSizeBytes,
                    UploadedAtUtc = d.UploadedAtUtc
                })
                .ToList();

            // Construir breadcrumb si se está dentro de una carpeta.
            if (folderId.HasValue)
            {
                viewModel.Breadcrumb = BuildBreadcrumb(folderId.Value, userId);
            }

            // Registrar actividad de vista.
            LogActivity("View", "MyStorage", userId,
                $"Accedió a almacenamiento personal (Carpeta: {folderId?.ToString() ?? "Raíz"})", true);

            return View(viewModel);
        }

        // =====================================================
        // CREAR CARPETA
        // =====================================================
        // Crea una carpeta hija dentro de la carpeta indicada (o en raíz si no se indica).
        // Validaciones:
        // - Nombre no vacío y longitud <= 200.
        // - No duplicar nombre en el mismo nivel del árbol para el usuario.
        // Respuesta JSON (éxito o error) para manejo vía AJAX.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult CreateFolder(string folderName, int? parentFolderId)
        {
            var userId = User.Identity.GetUserId();

            if (string.IsNullOrWhiteSpace(folderName))
                return Json(new { success = false, message = "El nombre de la carpeta no puede estar vacío." });

            if (folderName.Length > 200)
                return Json(new { success = false, message = "El nombre de la carpeta es demasiado largo (máximo 200 caracteres)." });

            // Validar duplicado a mismo nivel.
            var exists = _db.UserFolders.Any(f =>
                f.UserId == userId &&
                f.FolderName == folderName &&
                f.ParentFolderId == parentFolderId);

            if (exists)
                return Json(new { success = false, message = "Ya existe una carpeta con ese nombre en esta ubicación." });

            var folder = new UserFolder
            {
                UserId = userId,
                FolderName = folderName,
                ParentFolderId = parentFolderId,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.UserFolders.Add(folder);
            _db.SaveChanges();

            LogActivity("Create", "UserFolder", folder.Id.ToString(),
                $"Carpeta creada: {folderName}", true);

            return Json(new { success = true, message = "Carpeta creada exitosamente.", folderId = folder.Id });
        }

        // =====================================================
        // SUBIR DOCUMENTO (PDF PERSONAL)
        // =====================================================
        // Sube un archivo PDF a la carpeta indicada (o a la raíz si es null).
        // Validaciones:
        // - Archivo presente y con extensión .pdf.
        // - Verifica y respeta la cuota de almacenamiento del usuario.
        // - Valida que la carpeta (si se envía) pertenezca al usuario.
        // Persistencia:
        // - Guarda el archivo físicamente con nombre único.
        // - Registra el Document (Type=3) y actualiza la cuota.
        // Redirige a la vista principal con mensajes en TempData.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult UploadDocument(int? folderId, HttpPostedFileBase file)
        {
            var userId = User.Identity.GetUserId();

            if (file == null || file.ContentLength == 0)
            {
                TempData["err"] = "Debe seleccionar un archivo.";
                return RedirectToAction("MyStorage", new { folderId });
            }

            if (!IsPdf(file))
            {
                TempData["err"] = "Solo se permiten archivos PDF.";
                return RedirectToAction("MyStorage", new { folderId });
            }

            // Obtener o crear cuota de almacenamiento.
            var quota = _db.UserStorageQuotas.FirstOrDefault(q => q.UserId == userId);
            if (quota == null)
            {
                quota = new UserStorageQuota
                {
                    UserId = userId,
                    MaxStorageBytes = DEFAULT_QUOTA_BYTES,
                    CurrentUsageBytes = 0,
                    LastUpdatedUtc = DateTime.UtcNow
                };
                _db.UserStorageQuotas.Add(quota);
            }

            // Validar espacio disponible.
            if (quota.CurrentUsageBytes + file.ContentLength > quota.MaxStorageBytes)
            {
                TempData["err"] = $"No tiene suficiente espacio de almacenamiento. Disponible: {FormatBytes(quota.MaxStorageBytes - quota.CurrentUsageBytes)}";
                return RedirectToAction("MyStorage", new { folderId });
            }

            // Validar que la carpeta (si existe) pertenezca al usuario.
            if (folderId.HasValue)
            {
                var folder = _db.UserFolders.FirstOrDefault(f => f.Id == folderId.Value && f.UserId == userId);
                if (folder == null)
                {
                    TempData["err"] = "La carpeta seleccionada no existe o no tiene permisos para acceder.";
                    return RedirectToAction("MyStorage");
                }
            }

            // Asegurar directorios físicos.
            EnsureDir(UPLOADS_DIR);
            var userDir = $"{UPLOADS_DIR}/{userId}";
            EnsureDir(userDir);

            // Generar nombre seguro y único.
            var originalName = Path.GetFileName(file.FileName);
            var safeName = MakeSafeFileName(originalName);
            var uniqueName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{safeName}";

            // Guardar archivo.
            var relPath = $"{userDir}/{uniqueName}";
            var absPath = Server.MapPath(relPath);
            file.SaveAs(absPath);

            // Registrar documento personal.
            var doc = new Document
            {
                Type = 3, // 3 = Documento personal
                OwnerUserId = userId,
                UserFolderId = folderId,
                FileName = originalName,
                StoredPath = relPath,
                FileSizeBytes = file.ContentLength,
                UploadedAtUtc = DateTime.UtcNow
            };

            _db.Documents.Add(doc);

            // Actualizar cuota de almacenamiento.
            quota.CurrentUsageBytes += file.ContentLength;
            quota.LastUpdatedUtc = DateTime.UtcNow;

            _db.SaveChanges();

            LogActivity("Upload", "Document", doc.Id.ToString(),
                $"Documento personal subido: {originalName} ({FormatBytes(file.ContentLength)})", true);

            TempData["ok"] = "Documento subido correctamente.";
            return RedirectToAction("MyStorage", new { folderId });
        }

        // =====================================================
        // ELIMINAR CARPETA (CON ELIMINACIÓN RECURSIVA)
        // =====================================================
        // Elimina una carpeta y todo su contenido (subcarpetas y documentos) de forma recursiva.
        // Validaciones:
        // - Verifica existencia/permisos.
        // - Elimina físicamente todos los archivos asociados.
        // - Actualiza la cuota de almacenamiento del usuario.
        // Respuesta JSON para manejo vía AJAX.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteFolder(int folderId)
        {
            var userId = User.Identity.GetUserId();

            var folder = _db.UserFolders.FirstOrDefault(f => f.Id == folderId && f.UserId == userId);
            if (folder == null)
                return Json(new { success = false, message = "La carpeta no existe o no tiene permisos." });

            try
            {
                // Calcular el espacio total a liberar antes de eliminar
                long totalBytesToFree = CalculateFolderSize(folderId, userId);

                // Eliminar recursivamente la carpeta y su contenido
                DeleteFolderRecursive(folderId, userId);

                // Actualizar la cuota del usuario
                var quota = _db.UserStorageQuotas.FirstOrDefault(q => q.UserId == userId);
                if (quota != null)
                {
                    quota.CurrentUsageBytes -= totalBytesToFree;
                    if (quota.CurrentUsageBytes < 0) quota.CurrentUsageBytes = 0;
                    quota.LastUpdatedUtc = DateTime.UtcNow;
                }

                _db.SaveChanges();

                LogActivity("Delete", "UserFolder", folderId.ToString(),
                    $"Carpeta eliminada recursivamente: {folder.FolderName} ({FormatBytes(totalBytesToFree)} liberados)", true);

                return Json(new { success = true, message = "Carpeta eliminada exitosamente junto con todo su contenido." });
            }
            catch (Exception ex)
            {
                LogActivity("Delete", "UserFolder", folderId.ToString(),
                    $"Error al eliminar carpeta: {folder.FolderName} - {ex.Message}", false);

                return Json(new { success = false, message = "Ocurrió un error al eliminar la carpeta. Por favor, intente nuevamente." });
            }
        }

        // =====================================================
        // ELIMINAR DOCUMENTO (PDF PERSONAL)
        // =====================================================
        // Elimina un documento personal del usuario y descuenta su tamaño de la cuota.
        // Pasos:
        // - Verifica existencia/permisos del documento.
        // - Elimina el archivo físico (si existe) y el registro en BD.
        // - Actualiza la cuota de almacenamiento.
        // Redirige a la carpeta actual con mensaje de resultado.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteDocument(int documentId, int? currentFolderId)
        {
            var userId = User.Identity.GetUserId();

            var doc = _db.Documents.FirstOrDefault(d =>
                d.Id == documentId &&
                d.OwnerUserId == userId &&
                d.Type == 3);

            if (doc == null)
            {
                TempData["err"] = "El documento no existe o no tiene permisos.";
                return RedirectToAction("MyStorage", new { folderId = currentFolderId });
            }

            // Intentar eliminar el archivo físico.
            var physicalPath = Server.MapPath(doc.StoredPath);
            if (System.IO.File.Exists(physicalPath))
            {
                try
                {
                    System.IO.File.Delete(physicalPath);
                }
                catch
                {
                    // Si falla la eliminación del archivo físico, continuar con la lógica.
                }
            }

            var fileSize = doc.FileSizeBytes;
            var fileName = doc.FileName;

            _db.Documents.Remove(doc);

            // Actualizar cuota del usuario.
            var quota = _db.UserStorageQuotas.FirstOrDefault(q => q.UserId == userId);
            if (quota != null)
            {
                quota.CurrentUsageBytes -= fileSize;
                if (quota.CurrentUsageBytes < 0) quota.CurrentUsageBytes = 0;
                quota.LastUpdatedUtc = DateTime.UtcNow;
            }

            _db.SaveChanges();

            LogActivity("Delete", "Document", documentId.ToString(),
                $"Documento eliminado: {fileName}", true);

            TempData["ok"] = "Documento eliminado correctamente.";
            return RedirectToAction("MyStorage", new { folderId = currentFolderId });
        }

        // =====================================================
        // DESCARGAR DOCUMENTO PERSONAL (PDF)
        // =====================================================
        // Descarga un PDF personal del usuario si existe y pertenece al mismo.
        // Valida la existencia del archivo físico antes de retornar el FileResult.
        public ActionResult DownloadPersonal(int id)
        {
            var userId = User.Identity.GetUserId();

            var doc = _db.Documents.FirstOrDefault(d =>
                d.Id == id &&
                d.OwnerUserId == userId &&
                d.Type == 3);

            if (doc == null)
            {
                TempData["err"] = "Documento no encontrado.";
                return RedirectToAction("MyStorage");
            }

            var physical = Server.MapPath(doc.StoredPath);
            if (!System.IO.File.Exists(physical))
            {
                TempData["err"] = "El archivo físico no existe en el servidor.";
                return RedirectToAction("MyStorage");
            }

            LogActivity("Download", "Document", doc.Id.ToString(),
                $"Descarga documento personal: {doc.FileName}", true);

            return File(physical, "application/pdf", doc.FileName);
        }

        // =====================================================
        // VISTA PREVIA DE DOCUMENTO PERSONAL (PDF)
        // =====================================================
        // Muestra una vista con la previsualización del PDF (metadatos en ViewBag).
        // Registra la actividad de vista previa.
        public ActionResult PreviewPersonal(int id)
        {
            var userId = User.Identity.GetUserId();

            var doc = _db.Documents.FirstOrDefault(d =>
                d.Id == id &&
                d.OwnerUserId == userId &&
                d.Type == 3);

            if (doc == null)
                return HttpNotFound();

            ViewBag.DocumentId = id;
            ViewBag.DocumentName = doc.FileName;

            LogActivity("Preview", "Document", doc.Id.ToString(),
                $"Vista previa documento personal: {doc.FileName}", true);

            return View();
        }

        // =====================================================
        // OBTENER CONTENIDO PDF PARA VISTA PREVIA
        // =====================================================
        // Retorna el archivo PDF como FileResult para ser consumido por el visor en la vista.
        // Valida propiedad del documento y existencia del archivo.
        public ActionResult GetPdfDataPersonal(int id)
        {
            var userId = User.Identity.GetUserId();

            var doc = _db.Documents.FirstOrDefault(d =>
                d.Id == id &&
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
        // Calcula el total de bytes utilizados por documentos personales del usuario.
        private long CalculateUserStorage(string userId)
        {
            return _db.Documents
                .Where(d => d.OwnerUserId == userId && d.Type == 3)
                .Sum(d => (long?)d.FileSizeBytes) ?? 0;
        }

        // Calcula el tamaño total de una carpeta y todas sus subcarpetas recursivamente.
        private long CalculateFolderSize(int folderId, string userId)
        {
            long totalSize = 0;

            // Sumar tamaño de documentos en esta carpeta
            totalSize += _db.Documents
                .Where(d => d.UserFolderId == folderId && d.OwnerUserId == userId && d.Type == 3)
                .Sum(d => (long?)d.FileSizeBytes) ?? 0;

            // Obtener subcarpetas
            var subfolders = _db.UserFolders
                .Where(f => f.ParentFolderId == folderId && f.UserId == userId)
                .Select(f => f.Id)
                .ToList();

            // Sumar tamaño de cada subcarpeta recursivamente
            foreach (var subfolderId in subfolders)
            {
                totalSize += CalculateFolderSize(subfolderId, userId);
            }

            return totalSize;
        }

        // Elimina recursivamente una carpeta, sus subcarpetas y todos los documentos.
        private void DeleteFolderRecursive(int folderId, string userId)
        {
            // Obtener todas las subcarpetas
            var subfolders = _db.UserFolders
                .Where(f => f.ParentFolderId == folderId && f.UserId == userId)
                .ToList();

            // Eliminar recursivamente cada subcarpeta
            foreach (var subfolder in subfolders)
            {
                DeleteFolderRecursive(subfolder.Id, userId);
            }

            // Obtener todos los documentos en esta carpeta
            var documents = _db.Documents
                .Where(d => d.UserFolderId == folderId && d.OwnerUserId == userId && d.Type == 3)
                .ToList();

            // Eliminar físicamente cada archivo y su registro
            foreach (var doc in documents)
            {
                // Eliminar archivo físico
                var physicalPath = Server.MapPath(doc.StoredPath);
                if (System.IO.File.Exists(physicalPath))
                {
                    try
                    {
                        System.IO.File.Delete(physicalPath);
                    }
                    catch
                    {
                        // Continuar aunque falle la eliminación física
                    }
                }

                // Eliminar registro de BD
                _db.Documents.Remove(doc);
            }

            // Finalmente, eliminar la carpeta actual
            var folder = _db.UserFolders.FirstOrDefault(f => f.Id == folderId && f.UserId == userId);
            if (folder != null)
            {
                _db.UserFolders.Remove(folder);
            }
        }

        // Construye el breadcrumb desde la carpeta actual hacia la raíz del usuario.
        private List<BreadcrumbItem> BuildBreadcrumb(int folderId, string userId)
        {
            var breadcrumb = new List<BreadcrumbItem>();
            var currentFolder = _db.UserFolders.FirstOrDefault(f => f.Id == folderId && f.UserId == userId);

            while (currentFolder != null)
            {
                breadcrumb.Insert(0, new BreadcrumbItem
                {
                    FolderId = currentFolder.Id,
                    FolderName = currentFolder.FolderName
                });

                if (currentFolder.ParentFolderId.HasValue)
                {
                    currentFolder = _db.UserFolders.FirstOrDefault(f => f.Id == currentFolder.ParentFolderId.Value);
                }
                else
                {
                    currentFolder = null;
                }
            }

            return breadcrumb;
        }

        // Verifica que el archivo subido sea PDF por su extensión.
        private bool IsPdf(HttpPostedFileBase file)
        {
            if (file == null) return false;
            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant();
            return ext == ".pdf";
        }

        // Asegura que exista el directorio físico correspondiente a la ruta virtual.
        private void EnsureDir(string virtualPath)
        {
            var abs = Server.MapPath(virtualPath);
            if (!Directory.Exists(abs))
                Directory.CreateDirectory(abs);
        }

        // Limpia un nombre de archivo reemplazando caracteres inválidos por '_'.
        private string MakeSafeFileName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name;
        }

        // Formatea bytes en unidades legibles (B, KB, MB, GB).
        private string FormatBytes(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB" };
            double len = bytes;
            int order = 0;
            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len = len / 1024;
            }
            return $"{len:0.##} {sizes[order]}";
        }

        // Registra actividades del usuario relacionadas con almacenamiento (segura frente a errores).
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
                // Intencionalmente silencioso para no romper el flujo en caso de error de logging.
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
    // ViewModels
    // =========================================================
    // Modelos de apoyo para la vista de almacenamiento personal.
    public class MyStorageViewModel
    {
        public int? CurrentFolderId { get; set; }
        public long MaxStorageBytes { get; set; }
        public long CurrentUsageBytes { get; set; }
        public int UsagePercentage { get; set; }
        public List<FolderViewModel> Folders { get; set; } = new List<FolderViewModel>();
        public List<StorageDocumentViewModel> Documents { get; set; } = new List<StorageDocumentViewModel>();
        public List<BreadcrumbItem> Breadcrumb { get; set; } = new List<BreadcrumbItem>();
    }

    public class FolderViewModel
    {
        public int Id { get; set; }
        public string FolderName { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public int FileCount { get; set; }
    }

    public class StorageDocumentViewModel
    {
        public int Id { get; set; }
        public string FileName { get; set; }
        public long FileSizeBytes { get; set; }
        public DateTime UploadedAtUtc { get; set; }
    }

    public class BreadcrumbItem
    {
        public int FolderId { get; set; }
        public string FolderName { get; set; }
    }
}