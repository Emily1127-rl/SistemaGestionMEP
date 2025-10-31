using System;
using System.ComponentModel.DataAnnotations;

namespace Sistema_Gestion_MEP.Models
{
    public class UserStorageQuota
    {
        [Key]
        public string UserId { get; set; }

        public long MaxStorageBytes { get; set; } = 104857600;

        public long CurrentUsageBytes { get; set; } = 0;

        public DateTime LastUpdatedUtc { get; set; }

        public virtual ApplicationUser User { get; set; }
    }
}