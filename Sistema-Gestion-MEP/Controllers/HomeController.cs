using System.Threading.Tasks;
using System.Web.Mvc;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.Owin;

namespace Sistema_Gestion_MEP.Controllers
{
    // Controlador principal del sistema.
    // Es el punto de entrada después de iniciar sesión y está protegido con [Authorize].
    // Solo los usuarios autenticados pueden acceder a sus acciones.
    [Authorize]
    public class HomeController : Controller
    {
        // =====================================================
        // PÁGINA DE INICIO
        // =====================================================
        // Acción principal que muestra el panel o menú principal.
        // No realiza ninguna lógica ni consulta a la base de datos.
        // La vista (Index.cshtml) se encarga de mostrar el contenido dinámico,
        // como tarjetas, accesos o menús según el rol del usuario.
        public ActionResult Index()
        {
            // Retorna la vista principal (Views/Home/Index.cshtml)
            return View();
        }
    }
}
