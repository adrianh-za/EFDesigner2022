using Microsoft.EntityFrameworkCore;

namespace EFCoreImport;

public sealed class ImportContext(DbContextOptions<ImportContext> options) : DbContext(options)
{
   protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
   {
      if (!optionsBuilder.IsConfigured)
         optionsBuilder.UseSqlite("Data Source=:memory:");
   }

   protected override void OnModelCreating(ModelBuilder modelBuilder)
   {
      modelBuilder.Entity<Project>().HasKey(project => new { project.Id, project.Edition });
      modelBuilder.Entity<Project>()
                  .HasMany(project => project.Tags)
#if NET7_0_OR_GREATER
                  .WithMany()
#else
                  // EF Core 6 can't map a one-sided many-to-many, so its build gives Tag the other end.
                  .WithMany(tag => tag.Projects)
#endif
                  .UsingEntity<Dictionary<string, object>>(
                     "ProjectTags",
                     join => join.HasOne<Tag>().WithMany().HasForeignKey("TagId"),
                     join => join.HasOne<Project>().WithMany().HasForeignKey("ProjectId", "ProjectEdition"),
                     join =>
                     {
                        join.ToTable("ProjectTags");
                        join.Property<int>("TagId").HasColumnName("tag_ref");
                        join.Property<int>("ProjectId").HasColumnName("project_ref");
                        join.Property<int>("ProjectEdition").HasColumnName("project_edition");
                     });

      modelBuilder.Entity<Project>()
                  .HasOne(project => project.Owner)
                  .WithMany()
                  .HasForeignKey(project => project.OwnerId)
                  .IsRequired();
      modelBuilder.Entity<Project>().Property(project => project.OwnerId).HasColumnName("owner_ref");

      modelBuilder.Entity<Owner>()
                  .HasOne(owner => owner.Profile)
                  .WithOne(profile => profile.Owner)
                  .HasForeignKey<OwnerProfile>(profile => profile.OwnerId)
                  .IsRequired();
   }
}

public enum ProjectStatus
{
   Planned,
   Active
}

public sealed class Project
{
   public int Id { get; set; }
   public int Edition { get; set; }
   public ProjectStatus? Status { get; set; }
   public List<Tag> Tags { get; } = [];
   public int OwnerId { get; set; }
   public Owner Owner { get; set; } = null!;
}

public sealed class Tag
{
   public int Id { get; set; }
#if !NET7_0_OR_GREATER
   public List<Project> Projects { get; } = [];
#endif
}

public sealed class Owner
{
   public int Id { get; set; }
   public OwnerProfile? Profile { get; set; }
}

public sealed class OwnerProfile
{
   public int Id { get; set; }
   public int OwnerId { get; set; }
   public Owner Owner { get; set; } = null!;
}
