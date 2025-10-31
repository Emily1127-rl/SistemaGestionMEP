using System;
using System.Linq;
using System.Web.Mvc;
using Microsoft.AspNet.Identity;
using Sistema_Gestion_MEP.Models;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador encargado de la gestión del carrito de compra y el proceso de checkout de documentos.
    // Solo puede ser accedido por usuarios con el rol "Profesor".
    [Authorize(Roles = "Profesor")]
    public class CartController : Controller
    {
        // Contexto principal de base de datos.
        private readonly ApplicationDbContext db = new ApplicationDbContext();

        // =====================================================
        // CARRITO: LISTADO
        // =====================================================
        // Muestra los ítems del carrito del usuario autenticado.
        // Calcula totales y expone métricas a la vista (Total, ItemCount).
        public ActionResult MyCart()
        {
            var userId = User.Identity.GetUserId();

            var cartItems = db.CartItems
                .Where(c => c.UserId == userId)
                .Select(c => new CartItemViewModel
                {
                    Id = c.Id,
                    DocumentId = c.DocumentId,
                    AddedAtUtc = c.AddedAtUtc,
                    DocumentName = c.Document.FileName,
                    Price = c.Document.PriceCRC,
                    SpecialtyName = c.Document.Specialty.Name,
                    TermLabel = c.Document.Term.Label,
                    TermYear = c.Document.Term.Year,
                    FileSizeBytes = c.Document.FileSizeBytes
                })
                .OrderBy(c => c.AddedAtUtc)
                .ToList();

            var total = cartItems.Sum(c => c.Price ?? 0);

            ViewBag.Total = total;
            ViewBag.ItemCount = cartItems.Count;

            LogActivity("View", "Cart", userId, $"Visualizó carrito con {cartItems.Count} items", true);

            return View(cartItems);
        }

        // =====================================================
        // CARRITO: REMOVER ÍTEM
        // =====================================================
        // Remueve un elemento específico del carrito del usuario.
        // En caso de inexistencia o falta de permiso, muestra mensaje y redirige.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult RemoveFromCart(int cartItemId)
        {
            var userId = User.Identity.GetUserId();

            var cartItem = db.CartItems.FirstOrDefault(c => c.Id == cartItemId && c.UserId == userId);
            if (cartItem == null)
            {
                TempData["err"] = "El elemento del carrito no existe.";
                return RedirectToAction("MyCart");
            }

            var documentName = cartItem.Document?.FileName ?? "Documento";

            db.CartItems.Remove(cartItem);
            db.SaveChanges();

            LogActivity("Remove", "CartItem", cartItemId.ToString(),
                $"Documento {documentName} removido del carrito", true);

            TempData["ok"] = "Documento removido del carrito exitosamente.";
            return RedirectToAction("MyCart");
        }

        // =====================================================
        // CARRITO: VACIAR TODO
        // =====================================================
        // Elimina todos los ítems del carrito del usuario.
        // Si ya está vacío, informa y redirige a la vista del carrito.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ClearCart()
        {
            var userId = User.Identity.GetUserId();

            var cartItems = db.CartItems.Where(c => c.UserId == userId).ToList();

            if (!cartItems.Any())
            {
                TempData["info"] = "El carrito ya está vacío.";
                return RedirectToAction("MyCart");
            }

            var itemCount = cartItems.Count;

            db.CartItems.RemoveRange(cartItems);
            db.SaveChanges();

            LogActivity("Clear", "Cart", userId, $"Carrito vaciado ({itemCount} items)", true);

            TempData["ok"] = "Carrito vaciado exitosamente.";
            return RedirectToAction("MyCart");
        }

        // =====================================================
        // CHECKOUT: RESUMEN
        // =====================================================
        // Muestra el resumen del checkout con los ítems actuales del carrito.
        // Si el carrito está vacío, redirige a la vista del carrito con mensaje.
        public ActionResult Checkout()
        {
            var userId = User.Identity.GetUserId();

            var cartItems = db.CartItems
                .Where(c => c.UserId == userId)
                .Select(c => new CheckoutItemViewModel
                {
                    Id = c.Id,
                    DocumentId = c.DocumentId,
                    DocumentName = c.Document.FileName,
                    Price = c.Document.PriceCRC,
                    SpecialtyName = c.Document.Specialty.Name,
                    TermLabel = c.Document.Term.Label,
                    TermYear = c.Document.Term.Year,
                    SpecialtyId = c.Document.SpecialtyId.Value,
                    TermId = c.Document.TermId.Value
                })
                .ToList();

            if (!cartItems.Any())
            {
                TempData["err"] = "El carrito está vacío.";
                return RedirectToAction("MyCart");
            }

            var total = cartItems.Sum(c => c.Price ?? 0);

            ViewBag.Total = total;
            ViewBag.ItemCount = cartItems.Count;

            LogActivity("View", "Checkout", userId, $"Accedió a checkout con {cartItems.Count} items", true);

            return View(cartItems);
        }

        // =====================================================
        // CHECKOUT: PROCESAR PAGO (SIMULACIÓN)
        // =====================================================
        // Procesa el pago simulado para todos los ítems del carrito.
        // Crea un registro de pago por documento, vacía el carrito y notifica por TempData.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ProcessPayment(string paymentReference)
        {
            var userId = User.Identity.GetUserId();

            if (string.IsNullOrWhiteSpace(paymentReference))
            {
                TempData["err"] = "Debe ingresar una referencia de pago.";
                return RedirectToAction("Checkout");
            }

            var cartItems = db.CartItems
                .Where(c => c.UserId == userId)
                .ToList();

            if (!cartItems.Any())
            {
                TempData["err"] = "El carrito está vacío.";
                return RedirectToAction("MyCart");
            }

            var total = cartItems.Sum(c => c.Document.PriceCRC ?? 0);

            // Crea una simulación de pago por cada documento del carrito.
            foreach (var item in cartItems)
            {
                var payment = new PaymentSimulation
                {
                    UserId = userId,
                    DocumentId = item.DocumentId,
                    PaymentType = "Document",
                    AmountCRC = item.Document.PriceCRC,
                    Status = "Paid",
                    Reference = paymentReference,
                    PaidAtUtc = DateTime.UtcNow,
                    DocumentName = item.Document.FileName
                };

                db.PaymentSimulations.Add(payment);
            }

            // Vaciar el carrito y persistir cambios.
            db.CartItems.RemoveRange(cartItems);
            db.SaveChanges();

            LogActivity("Payment", "Cart", userId,
                $"Pago procesado: {cartItems.Count} documentos, Total: {total:C0}, Ref: {paymentReference}", true);

            TempData["ok"] = $"Pago procesado exitosamente. Total: {total:C0}. Sus documentos ya están disponibles para descarga.";
            return RedirectToAction("MyAccess", "Access");
        }

        // =====================================================
        // HELPERS
        // =====================================================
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
                db.ActivityLogs.Add(log);
                db.SaveChanges();
            }
            catch
            {
                // Intencional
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
    }

    // =========================================================
    // ViewModels
    // =========================================================
    // Elemento del carrito mostrado en la vista principal.
    public class CartItemViewModel
    {
        public int Id { get; set; }
        public int DocumentId { get; set; }
        public DateTime AddedAtUtc { get; set; }
        public string DocumentName { get; set; }
        public decimal? Price { get; set; }
        public string SpecialtyName { get; set; }
        public string TermLabel { get; set; }
        public int TermYear { get; set; }
        public long FileSizeBytes { get; set; }
    }

    // Elemento incluido en el resumen de checkout.
    public class CheckoutItemViewModel
    {
        public int Id { get; set; }
        public int DocumentId { get; set; }
        public string DocumentName { get; set; }
        public decimal? Price { get; set; }
        public string SpecialtyName { get; set; }
        public string TermLabel { get; set; }
        public int TermYear { get; set; }
        public int SpecialtyId { get; set; }
        public int TermId { get; set; }
    }
}
