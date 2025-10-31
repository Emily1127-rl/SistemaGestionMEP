namespace Sistema_Gestion_MEP.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class Inicial : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.ActivityLogs",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(),
                        Action = c.String(),
                        Entity = c.String(),
                        EntityId = c.String(),
                        Info = c.String(),
                        Ip = c.String(),
                        UserAgent = c.String(),
                        Success = c.Boolean(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false),
                    })
                .PrimaryKey(t => t.Id);
            
            CreateTable(
                "dbo.CartItems",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(nullable: false, maxLength: 128),
                        DocumentId = c.Int(nullable: false),
                        AddedAtUtc = c.DateTime(nullable: false),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Documents", t => t.DocumentId, cascadeDelete: true)
                .ForeignKey("dbo.AspNetUsers", t => t.UserId, cascadeDelete: true)
                .Index(t => t.UserId)
                .Index(t => t.DocumentId);
            
            CreateTable(
                "dbo.Documents",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Type = c.Int(nullable: false),
                        OwnerUserId = c.String(maxLength: 128),
                        SpecialtyId = c.Int(),
                        TermId = c.Int(),
                        UserFolderId = c.Int(),
                        FileName = c.String(),
                        StoredPath = c.String(),
                        FileSizeBytes = c.Long(nullable: false),
                        UploadedAtUtc = c.DateTime(nullable: false),
                        DeadlineUtc = c.DateTime(),
                        PriceCRC = c.Decimal(precision: 18, scale: 2),
                        IsActive = c.Boolean(nullable: false),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.AspNetUsers", t => t.OwnerUserId)
                .ForeignKey("dbo.Specialties", t => t.SpecialtyId)
                .ForeignKey("dbo.Terms", t => t.TermId)
                .ForeignKey("dbo.UserFolders", t => t.UserFolderId)
                .Index(t => t.OwnerUserId)
                .Index(t => t.SpecialtyId)
                .Index(t => t.TermId)
                .Index(t => t.UserFolderId);
            
            CreateTable(
                "dbo.AspNetUsers",
                c => new
                    {
                        Id = c.String(nullable: false, maxLength: 128),
                        FullName = c.String(),
                        PasswordResetToken = c.String(),
                        PasswordResetTokenExpiry = c.DateTime(),
                        Email = c.String(maxLength: 256),
                        EmailConfirmed = c.Boolean(nullable: false),
                        PasswordHash = c.String(),
                        SecurityStamp = c.String(),
                        PhoneNumber = c.String(),
                        PhoneNumberConfirmed = c.Boolean(nullable: false),
                        TwoFactorEnabled = c.Boolean(nullable: false),
                        LockoutEndDateUtc = c.DateTime(),
                        LockoutEnabled = c.Boolean(nullable: false),
                        AccessFailedCount = c.Int(nullable: false),
                        UserName = c.String(nullable: false, maxLength: 256),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.UserName, unique: true, name: "UserNameIndex");
            
            CreateTable(
                "dbo.AspNetUserClaims",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(nullable: false, maxLength: 128),
                        ClaimType = c.String(),
                        ClaimValue = c.String(),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.AspNetUsers", t => t.UserId, cascadeDelete: true)
                .Index(t => t.UserId);
            
            CreateTable(
                "dbo.AspNetUserLogins",
                c => new
                    {
                        LoginProvider = c.String(nullable: false, maxLength: 128),
                        ProviderKey = c.String(nullable: false, maxLength: 128),
                        UserId = c.String(nullable: false, maxLength: 128),
                    })
                .PrimaryKey(t => new { t.LoginProvider, t.ProviderKey, t.UserId })
                .ForeignKey("dbo.AspNetUsers", t => t.UserId, cascadeDelete: true)
                .Index(t => t.UserId);
            
            CreateTable(
                "dbo.AspNetUserRoles",
                c => new
                    {
                        UserId = c.String(nullable: false, maxLength: 128),
                        RoleId = c.String(nullable: false, maxLength: 128),
                    })
                .PrimaryKey(t => new { t.UserId, t.RoleId })
                .ForeignKey("dbo.AspNetUsers", t => t.UserId, cascadeDelete: true)
                .ForeignKey("dbo.AspNetRoles", t => t.RoleId, cascadeDelete: true)
                .Index(t => t.UserId)
                .Index(t => t.RoleId);
            
            CreateTable(
                "dbo.Specialties",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Name = c.String(),
                        IsActive = c.Boolean(nullable: false),
                    })
                .PrimaryKey(t => t.Id);
            
            CreateTable(
                "dbo.Terms",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Year = c.Int(nullable: false),
                        Label = c.String(),
                        OrderInYear = c.Int(nullable: false),
                        StartDate = c.DateTime(),
                        EndDate = c.DateTime(),
                    })
                .PrimaryKey(t => t.Id);
            
            CreateTable(
                "dbo.UserFolders",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(nullable: false, maxLength: 128),
                        FolderName = c.String(nullable: false, maxLength: 200),
                        ParentFolderId = c.Int(),
                        CreatedAtUtc = c.DateTime(nullable: false),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.UserFolders", t => t.ParentFolderId)
                .ForeignKey("dbo.AspNetUsers", t => t.UserId, cascadeDelete: true)
                .Index(t => t.UserId)
                .Index(t => t.ParentFolderId);
            
            CreateTable(
                "dbo.PaymentSimulations",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(maxLength: 128),
                        DocumentId = c.Int(),
                        DocumentName = c.String(),
                        PaymentType = c.String(),
                        AmountCRC = c.Decimal(precision: 18, scale: 2),
                        Status = c.String(),
                        Reference = c.String(),
                        PaidAtUtc = c.DateTime(),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Documents", t => t.DocumentId)
                .ForeignKey("dbo.AspNetUsers", t => t.UserId)
                .Index(t => t.UserId)
                .Index(t => t.DocumentId);
            
            CreateTable(
                "dbo.AspNetRoles",
                c => new
                    {
                        Id = c.String(nullable: false, maxLength: 128),
                        Name = c.String(nullable: false, maxLength: 256),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.Name, unique: true, name: "RoleNameIndex");
            
            CreateTable(
                "dbo.SpecialtyAccesses",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(maxLength: 128),
                        SpecialtyId = c.Int(nullable: false),
                        TermId = c.Int(nullable: false),
                        AccessGrantedUtc = c.DateTime(nullable: false),
                        DeadlineUtc = c.DateTime(),
                        IsActive = c.Boolean(nullable: false),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Specialties", t => t.SpecialtyId, cascadeDelete: true)
                .ForeignKey("dbo.Terms", t => t.TermId, cascadeDelete: true)
                .ForeignKey("dbo.AspNetUsers", t => t.UserId)
                .Index(t => t.UserId)
                .Index(t => t.SpecialtyId)
                .Index(t => t.TermId);
            
            CreateTable(
                "dbo.UserStorageQuotas",
                c => new
                    {
                        UserId = c.String(nullable: false, maxLength: 128),
                        MaxStorageBytes = c.Long(nullable: false),
                        CurrentUsageBytes = c.Long(nullable: false),
                        LastUpdatedUtc = c.DateTime(nullable: false),
                        User_Id = c.String(maxLength: 128),
                    })
                .PrimaryKey(t => t.UserId)
                .ForeignKey("dbo.AspNetUsers", t => t.User_Id)
                .Index(t => t.User_Id);
            
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.UserStorageQuotas", "User_Id", "dbo.AspNetUsers");
            DropForeignKey("dbo.SpecialtyAccesses", "UserId", "dbo.AspNetUsers");
            DropForeignKey("dbo.SpecialtyAccesses", "TermId", "dbo.Terms");
            DropForeignKey("dbo.SpecialtyAccesses", "SpecialtyId", "dbo.Specialties");
            DropForeignKey("dbo.AspNetUserRoles", "RoleId", "dbo.AspNetRoles");
            DropForeignKey("dbo.PaymentSimulations", "UserId", "dbo.AspNetUsers");
            DropForeignKey("dbo.PaymentSimulations", "DocumentId", "dbo.Documents");
            DropForeignKey("dbo.CartItems", "UserId", "dbo.AspNetUsers");
            DropForeignKey("dbo.CartItems", "DocumentId", "dbo.Documents");
            DropForeignKey("dbo.Documents", "UserFolderId", "dbo.UserFolders");
            DropForeignKey("dbo.UserFolders", "UserId", "dbo.AspNetUsers");
            DropForeignKey("dbo.UserFolders", "ParentFolderId", "dbo.UserFolders");
            DropForeignKey("dbo.Documents", "TermId", "dbo.Terms");
            DropForeignKey("dbo.Documents", "SpecialtyId", "dbo.Specialties");
            DropForeignKey("dbo.Documents", "OwnerUserId", "dbo.AspNetUsers");
            DropForeignKey("dbo.AspNetUserRoles", "UserId", "dbo.AspNetUsers");
            DropForeignKey("dbo.AspNetUserLogins", "UserId", "dbo.AspNetUsers");
            DropForeignKey("dbo.AspNetUserClaims", "UserId", "dbo.AspNetUsers");
            DropIndex("dbo.UserStorageQuotas", new[] { "User_Id" });
            DropIndex("dbo.SpecialtyAccesses", new[] { "TermId" });
            DropIndex("dbo.SpecialtyAccesses", new[] { "SpecialtyId" });
            DropIndex("dbo.SpecialtyAccesses", new[] { "UserId" });
            DropIndex("dbo.AspNetRoles", "RoleNameIndex");
            DropIndex("dbo.PaymentSimulations", new[] { "DocumentId" });
            DropIndex("dbo.PaymentSimulations", new[] { "UserId" });
            DropIndex("dbo.UserFolders", new[] { "ParentFolderId" });
            DropIndex("dbo.UserFolders", new[] { "UserId" });
            DropIndex("dbo.AspNetUserRoles", new[] { "RoleId" });
            DropIndex("dbo.AspNetUserRoles", new[] { "UserId" });
            DropIndex("dbo.AspNetUserLogins", new[] { "UserId" });
            DropIndex("dbo.AspNetUserClaims", new[] { "UserId" });
            DropIndex("dbo.AspNetUsers", "UserNameIndex");
            DropIndex("dbo.Documents", new[] { "UserFolderId" });
            DropIndex("dbo.Documents", new[] { "TermId" });
            DropIndex("dbo.Documents", new[] { "SpecialtyId" });
            DropIndex("dbo.Documents", new[] { "OwnerUserId" });
            DropIndex("dbo.CartItems", new[] { "DocumentId" });
            DropIndex("dbo.CartItems", new[] { "UserId" });
            DropTable("dbo.UserStorageQuotas");
            DropTable("dbo.SpecialtyAccesses");
            DropTable("dbo.AspNetRoles");
            DropTable("dbo.PaymentSimulations");
            DropTable("dbo.UserFolders");
            DropTable("dbo.Terms");
            DropTable("dbo.Specialties");
            DropTable("dbo.AspNetUserRoles");
            DropTable("dbo.AspNetUserLogins");
            DropTable("dbo.AspNetUserClaims");
            DropTable("dbo.AspNetUsers");
            DropTable("dbo.Documents");
            DropTable("dbo.CartItems");
            DropTable("dbo.ActivityLogs");
        }
    }
}
