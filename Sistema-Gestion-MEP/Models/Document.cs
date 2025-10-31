using System;
using System.ComponentModel.DataAnnotations;

namespace Sistema_Gestion_MEP.Models
{
    public class Document
    {
        public int Id { get; set; }
        public int Type { get; set; }
        public string OwnerUserId { get; set; }
        public int? SpecialtyId { get; set; }
        public int? TermId { get; set; }
        public int? UserFolderId { get; set; }
        public string FileName { get; set; }
        public string StoredPath { get; set; }
        public long FileSizeBytes { get; set; }
        public DateTime UploadedAtUtc { get; set; }
        public DateTime? DeadlineUtc { get; set; }
        public decimal? PriceCRC { get; set; }
        public bool IsActive { get; set; } = true;
        public virtual Specialty Specialty { get; set; }
        public virtual Term Term { get; set; }
        public virtual UserFolder UserFolder { get; set; }
        public virtual ApplicationUser OwnerUser { get; set; }
    }
}