using System;
using System.ComponentModel.DataAnnotations;

namespace Sistema_Gestion_MEP.Models
{
    public class UserFolder
    {
        public int Id { get; set; }

        [Required]
        public string UserId { get; set; }

        [Required]
        [MaxLength(200)]
        public string FolderName { get; set; }

        public int? ParentFolderId { get; set; }

        public DateTime CreatedAtUtc { get; set; }

        public virtual ApplicationUser User { get; set; }
        public virtual UserFolder ParentFolder { get; set; }
    }
}