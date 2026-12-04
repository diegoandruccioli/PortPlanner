using System.ComponentModel.DataAnnotations;

namespace PortPlanner.Web.Features.Login
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Inserisci l'email.")]
        [Display(Name = "Email")]
        [DataType(DataType.EmailAddress)]
        public string Email { get; set; }

        [Required(ErrorMessage = "Inserisci la password.")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Password { get; set; }

        [Display(Name = "Rimani connesso")]
        public bool RememberMe { get; set; }

        public string ReturnUrl { get; set; }
    }
}
