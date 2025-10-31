using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;
using System;
using System.Data.Entity;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Sistema_Gestion_MEP.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; }

        public string PasswordResetToken { get; set; }
        public DateTime? PasswordResetTokenExpiry { get; set; }

        public async Task<ClaimsIdentity> GenerateUserIdentityAsync(UserManager<ApplicationUser> manager)
        {
            var userIdentity = await manager.CreateIdentityAsync(this, DefaultAuthenticationTypes.ApplicationCookie);
            return userIdentity;
        }
    }

    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext() : base("DefaultConnection", throwIfV1Schema: false) { }

        public static ApplicationDbContext Create() => new ApplicationDbContext();

        public DbSet<Specialty> Specialties { get; set; }
        public DbSet<Term> Terms { get; set; }
        public DbSet<SpecialtyAccess> SpecialtyAccesses { get; set; }
        public DbSet<Document> Documents { get; set; }
        public DbSet<PaymentSimulation> PaymentSimulations { get; set; }
        public DbSet<ActivityLog> ActivityLogs { get; set; }
        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<UserFolder> UserFolders { get; set; }
        public DbSet<UserStorageQuota> UserStorageQuotas { get; set; }
    }
}