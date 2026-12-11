using Microsoft.EntityFrameworkCore;

namespace EFCore11Import;

public sealed class ImportContext(DbContextOptions<ImportContext> options) : DbContext(options)
{
   protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
   {
      if (!optionsBuilder.IsConfigured)
         optionsBuilder.UseSqlite("Data Source=:memory:");
   }

   protected override void OnModelCreating(ModelBuilder modelBuilder)
   {
      modelBuilder.Entity<Project>()
                  .HasMany(project => project.Tags)
                  .WithMany()
                  .UsingEntity(join => join.ToTable("ProjectTags"));

      modelBuilder.Entity<Project>()
                  .HasOne(project => project.Owner)
                  .WithMany()
                  .HasForeignKey(project => project.OwnerId)
                  .IsRequired();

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
   public ProjectStatus? Status { get; set; }
   public List<Tag> Tags { get; } = [];
   public int OwnerId { get; set; }
   public Owner Owner { get; set; } = null!;
}

public sealed class Tag
{
   public int Id { get; set; }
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
