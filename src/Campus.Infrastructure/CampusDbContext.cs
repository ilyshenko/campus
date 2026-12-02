using Campus.Domain;
using Microsoft.EntityFrameworkCore;

namespace Campus.Infrastructure;

public sealed class CampusDbContext(DbContextOptions<CampusDbContext> options) : DbContext(options)
{
    public DbSet<ResponsiblePerson> People => Set<ResponsiblePerson>();
    public DbSet<Classroom> Classrooms => Set<Classroom>();
    public DbSet<MaterialResource> Resources => Set<MaterialResource>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<Software> Software => Set<Software>();
    public DbSet<AuditEvent> Events => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Classroom>().HasIndex(r => new { r.Building, r.Number }).IsUnique();
        model.Entity<Classroom>().HasOne(r => r.ResponsiblePerson).WithMany(p => p.Classrooms)
            .HasForeignKey(r => r.ResponsiblePersonId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<MaterialResource>().HasDiscriminator<string>("Category")
            .HasValue<Equipment>("equipment").HasValue<Furniture>("furniture");
        model.Entity<MaterialResource>().HasIndex(r => r.InventoryNumber).IsUnique();
        model.Entity<MaterialResource>().HasOne(r => r.Classroom).WithMany(r => r.Resources)
            .HasForeignKey(r => r.ClassroomId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Equipment>().HasMany(e => e.InstalledSoftware).WithMany(s => s.Equipments)
            .UsingEntity("SoftwareInstallations");
        model.Entity<Classroom>().ToTable(t => {
            t.HasCheckConstraint("CK_Classroom_Capacity", "Capacity BETWEEN 1 AND 1000");
            t.HasCheckConstraint("CK_Classroom_Area", "Area BETWEEN 1 AND 10000");
        });
        model.Entity<MaterialResource>().ToTable(t => t.HasCheckConstraint("CK_Resource_Condition", "Condition IN ('working','repair','retired')"));
        model.Entity<Software>().ToTable(t => t.HasCheckConstraint("CK_Software_License", "LicenseType IN ('commercial','free','academic')"));
    }
}
