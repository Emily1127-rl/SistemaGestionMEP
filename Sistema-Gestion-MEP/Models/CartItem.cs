using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Sistema_Gestion_MEP.Models
{
    public class CartItem
    {
        public int Id { get; set; }
        [Required]
        public string UserId { get; set; }
        [Required]
        public int DocumentId { get; set; }
        public DateTime AddedAtUtc { get; set; }
        public virtual ApplicationUser User { get; set; }
        public virtual Document Document { get; set; }
    }
}