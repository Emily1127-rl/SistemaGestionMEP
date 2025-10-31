using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.Owin;
using Microsoft.Owin.Security;
using Sistema_Gestion_MEP.Models;
using System;
using System.Data.Entity;
using System.Linq;
using System.Net.Mail;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador encargado de la autenticacion de usuarios.
    // Gestiona el inicio y cierre de sesion usando ASP.NET Identity y OWIN.
    public class AccountController : Controller
    {
        // Contexto principal de base de datos para registrar actividad
        private ApplicationDbContext _db;
        private ApplicationDbContext Db => _db ?? (_db = new ApplicationDbContext());

        // UserManager permite acceder a los metodos de autenticacion de Identity (FindAsync, CreateAsync, etc.)
        private UserManager<ApplicationUser> _userManager;
        public UserManager<ApplicationUser> UserManager =>
            _userManager ?? HttpContext.GetOwinContext().GetUserManager<UserManager<ApplicationUser>>();

        // Administrador de autenticacion (para emitir y cerrar cookies de sesion).
        private IAuthenticationManager Auth => HttpContext.GetOwinContext().Authentication;

        // =====================================================
        // FORMULARIO DE INICIO DE SESIÓN (GET)
        // =====================================================
        [AllowAnonymous]
        public ActionResult Login(string returnUrl)
        {
            if (User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Home");

            ViewBag.ReturnUrl = returnUrl;

            if (TempData["InactiveMessage"] != null)
            {
                ViewBag.ShowInactiveAlert = true;
                ViewBag.InactiveMessage = TempData["InactiveMessage"];
            }

            return View();
        }

        // =====================================================
        // PROCESAR INICIO DE SESIÓN (POST)
        // =====================================================
        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<ActionResult> Login(LoginViewModel model, string returnUrl)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await UserManager.FindAsync(model.Email, model.Password);
            if (user == null)
            {
                LogActivity(null, "Login", "Account", null,
                    $"Intento de login fallido para: {model.Email}", false);

                ModelState.AddModelError("", "Usuario o contraseña incorrectos.");
                return View(model);
            }

            if (user.LockoutEnabled && user.LockoutEndDateUtc.HasValue && user.LockoutEndDateUtc.Value > DateTime.UtcNow)
            {
                var localUntil = user.LockoutEndDateUtc.Value.ToLocalTime();
                var hastaTexto = localUntil.ToString("dd/MM/yyyy HH:mm");
                var msg = $"Tu cuenta está desactivada. Si necesitas acceso, por favor contacta al administrador.";

                LogActivity(user.Id, "Login", "Account", user.Id,
                    $"Intento de login con cuenta desactivada: {user.Email}", false);

                ViewBag.ShowInactiveAlert = true;
                ViewBag.InactiveMessage = msg;
                TempData["InactiveMessage"] = msg;

                ModelState.AddModelError("", "Esta cuenta ha sido desactivada. Por favor, contacte al administrador del sistema.");
                return View(model);
            }

            var identity = await user.GenerateUserIdentityAsync(UserManager);

            Auth.SignOut(DefaultAuthenticationTypes.ApplicationCookie);
            Auth.SignIn(new AuthenticationProperties { IsPersistent = model.RememberMe }, identity);

            LogActivity(user.Id, "Login", "Account", user.Id,
                $"Inicio de sesión exitoso: {user.Email} (RecordarSesion: {model.RememberMe})", true);

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

        // =====================================================
        // CIERRE DE SESIÓN
        // =====================================================
        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult LogOff()
        {
            var userId = User?.Identity?.GetUserId();
            var userEmail = User?.Identity?.Name;

            LogActivity(userId, "Logout", "Account", userId,
                $"Cierre de sesión: {userEmail}", true);

            Auth.SignOut(DefaultAuthenticationTypes.ApplicationCookie);
            return RedirectToAction("Login");
        }

        // =====================================================
        // OLVIDÉ MI CONTRASEÑA - FORMULARIO (GET)
        // =====================================================
        [AllowAnonymous]
        public ActionResult ForgotPassword()
        {
            return View();
        }

        // =====================================================
        // OLVIDÉ MI CONTRASEÑA - PROCESAR (POST)
        // =====================================================
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Buscar usuario por email
            var user = await UserManager.FindByEmailAsync(model.Email);

            // Por seguridad, siempre mostramos el mismo mensaje (no revelamos si el email existe)
            if (user == null)
            {
                LogActivity(null, "ForgotPassword", "Account", null,
                    $"Solicitud de recuperación para email no registrado: {model.Email}", false);

                ViewBag.ShowSuccessMessage = true;
                return View();
            }

            // Verificar si la cuenta está activa
            if (user.LockoutEnabled && user.LockoutEndDateUtc.HasValue && user.LockoutEndDateUtc.Value > DateTime.UtcNow)
            {
                LogActivity(user.Id, "ForgotPassword", "Account", user.Id,
                    $"Solicitud de recuperación para cuenta desactivada: {model.Email}", false);

                // No revelamos que la cuenta está desactivada por seguridad
                ViewBag.ShowSuccessMessage = true;
                return View();
            }

            try
            {
                // Generar token único y seguro
                string token = Guid.NewGuid().ToString("N");

                // Guardar token en la base de datos con expiración de 2 horas
                user.PasswordResetToken = token;
                user.PasswordResetTokenExpiry = DateTime.UtcNow.AddHours(2);
                await UserManager.UpdateAsync(user);

                // Construir URL de recuperación
                var resetUrl = Url.Action("ResetPassword", "Account",
                    new { token = token },
                    protocol: Request.Url.Scheme);

                // Enviar correo
                await SendPasswordResetEmail(model.Email, resetUrl);

                LogActivity(user.Id, "ForgotPassword", "Account", user.Id,
                    $"Token de recuperación generado y enviado a: {model.Email}", true);

                ViewBag.ShowSuccessMessage = true;
            }
            catch (Exception ex)
            {
                LogActivity(user?.Id, "ForgotPassword", "Account", user?.Id,
                    $"Error al enviar correo de recuperación: {ex.Message}", false);

                ModelState.AddModelError("", "Hubo un error al enviar el correo. Por favor, intente nuevamente.");
            }

            return View();
        }

        // =====================================================
        // RESTABLECER CONTRASEÑA - FORMULARIO (GET)
        // =====================================================
        [AllowAnonymous]
        public ActionResult ResetPassword(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                TempData["ErrorMessage"] = "El enlace de recuperación no es válido.";
                return RedirectToAction("Login");
            }

            // Verificar si el token existe y es válido
            var user = Db.Users.FirstOrDefault(u => u.PasswordResetToken == token);

            if (user == null || !user.PasswordResetTokenExpiry.HasValue ||
                user.PasswordResetTokenExpiry.Value < DateTime.UtcNow)
            {
                ViewBag.TokenExpired = true;
                return View(new ResetPasswordViewModel { Token = token });
            }

            return View(new ResetPasswordViewModel { Token = token });
        }

        // =====================================================
        // RESTABLECER CONTRASEÑA - PROCESAR (POST)
        // =====================================================
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // 1) Buscar usuario por tu token usando el contexto de UserManager
            var user = await UserManager.Users
                .SingleOrDefaultAsync(u => u.PasswordResetToken == model.Token);

            if (user == null)
            {
                ModelState.AddModelError("", "Token inválido o ya utilizado.");
                return View(model);
            }

            // 2) Verificar expiración del token (si aplicas fecha de expiración)
            if (user.PasswordResetTokenExpiry.HasValue && user.PasswordResetTokenExpiry.Value < DateTime.UtcNow)
            {
                ModelState.AddModelError("", "El enlace para restablecer la contraseña ha expirado.");
                return View(model);
            }

            // 3) Hash de la nueva contraseña con el PasswordHasher de Identity
            var hashed = UserManager.PasswordHasher.HashPassword(model.Password);
            user.PasswordHash = hashed;

            // 4) Limpiar token y expiación
            user.PasswordResetToken = null;
            user.PasswordResetTokenExpiry = null;

            // 5) Guardar usando el MISMO contexto de UserManager
            var result = await UserManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                foreach (var e in result.Errors) ModelState.AddModelError("", e);
                return View(model);
            }

            // (Opcional) Cerrar sesiones previas para mayor seguridad
            await UserManager.UpdateSecurityStampAsync(user.Id);

            TempData["ResetOk"] = "Tu contraseña fue actualizada correctamente.";
            return RedirectToAction("Login", "Account");
        }
        // =====================================================
        // HELPER: ENVIAR CORREO DE RECUPERACIÓN
        // =====================================================
        private async Task SendPasswordResetEmail(string email, string resetUrl)
        {
            var mailMessage = new MailMessage
            {
                From = new MailAddress("tu-email@gmail.com", "Sistema MEP"),
                Subject = "Recuperación de contraseña - Sistema MEP",
                IsBodyHtml = true,
                Body = $@"
                    <html>
                    <body style='font-family: Arial, sans-serif;'>
                        <div style='max-width: 600px; margin: 0 auto; padding: 20px;'>
                            <h2 style='color: #2a5298;'>Recuperación de Contraseña</h2>
                            <p>Hemos recibido una solicitud para restablecer tu contraseña.</p>
                            <p>Haz clic en el siguiente enlace para crear una nueva contraseña:</p>
                            <p style='margin: 30px 0;'>
                                <a href='{resetUrl}' 
                                   style='background-color: #2a5298; color: white; padding: 12px 30px; 
                                          text-decoration: none; border-radius: 5px; display: inline-block;'>
                                    Restablecer Contraseña
                                </a>
                            </p>
                            <p style='color: #666; font-size: 14px;'>
                                Este enlace expirará en 2 horas por seguridad.
                            </p>
                            <p style='color: #666; font-size: 14px;'>
                                Si no solicitaste este cambio, puedes ignorar este correo.
                            </p>
                            <hr style='margin: 30px 0; border: none; border-top: 1px solid #ddd;'>
                            <p style='color: #999; font-size: 12px;'>
                                Sistema de Gestión MEP<br>
                                Este es un correo automático, por favor no responder.
                            </p>
                        </div>
                    </body>
                    </html>"
            };

            mailMessage.To.Add(email);

            using (var smtpClient = new SmtpClient())
            {
                await smtpClient.SendMailAsync(mailMessage);
            }
        }

        // =====================================================
        // HELPER: AGREGAR ERRORES DEL IDENTITY RESULT
        // =====================================================
        private void AddErrors(IdentityResult result)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError("", error);
            }
        }

        // =====================================================
        // HELPER: REGISTRAR ACTIVIDAD
        // =====================================================
        private void LogActivity(string userId, string action, string entity, string entityId, string info, bool success)
        {
            try
            {
                var log = new ActivityLog
                {
                    UserId = userId,
                    Action = action,
                    Entity = entity,
                    EntityId = entityId,
                    Info = info,
                    Ip = Request?.UserHostAddress,
                    UserAgent = Request?.UserAgent,
                    Success = success,
                    CreatedAtUtc = DateTime.UtcNow
                };
                Db.ActivityLogs.Add(log);
                Db.SaveChanges();
            }
            catch
            {
                // Intencionalmente silencioso para no romper el flujo
            }
        }

        // =====================================================
        // LIBERAR RECURSOS
        // =====================================================
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _userManager?.Dispose();
                _db?.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // =====================================================
    // MODELOS DE VISTA
    // =====================================================

    public class LoginViewModel
    {
        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "El correo es obligatorio")]
        [System.ComponentModel.DataAnnotations.EmailAddress(ErrorMessage = "Ingrese un correo válido")]
        public string Email { get; set; }

        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "La contraseña es obligatoria")]
        [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Password)]
        public string Password { get; set; }

        public bool RememberMe { get; set; }
    }

    public class ForgotPasswordViewModel
    {
        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "El correo es obligatorio")]
        [System.ComponentModel.DataAnnotations.EmailAddress(ErrorMessage = "Ingrese un correo válido")]
        [System.ComponentModel.DataAnnotations.Display(Name = "Correo Electrónico")]
        public string Email { get; set; }
    }

    public class ResetPasswordViewModel
    {
        [System.ComponentModel.DataAnnotations.Required]
        public string Token { get; set; }

        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "La contraseña es obligatoria")]
        [System.ComponentModel.DataAnnotations.StringLength(100, ErrorMessage = "La {0} debe tener al menos {2} caracteres.", MinimumLength = 6)]
        [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Password)]
        [System.ComponentModel.DataAnnotations.Display(Name = "Nueva Contraseña")]
        public string Password { get; set; }

        [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Password)]
        [System.ComponentModel.DataAnnotations.Display(Name = "Confirmar Contraseña")]
        [System.ComponentModel.DataAnnotations.Compare("Password", ErrorMessage = "Las contraseñas no coinciden.")]
        public string ConfirmPassword { get; set; }
    }
}