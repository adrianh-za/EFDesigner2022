using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ex7_WebApi;

public sealed class CatalogContext(DbContextOptions<CatalogContext> options) : DbContext(options)
{
   public DbSet<Author> Authors => Set<Author>();
   public DbSet<Book> Books => Set<Book>();

   protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
   {
      if (!optionsBuilder.IsConfigured)
         optionsBuilder.UseSqlServer(Environment.GetEnvironmentVariable("EFDESIGNER_SQLSERVER"));
   }

   protected override void OnModelCreating(ModelBuilder modelBuilder)
   {
      modelBuilder.Entity<Author>().Property(a => a.Id).HasColumnName("author_id");
      modelBuilder.Entity<Author>().Property(a => a.Name).HasMaxLength(80).HasColumnName("display_name");
      modelBuilder.Entity<Book>().HasKey(b => new { b.Code, b.Edition });
      modelBuilder.Entity<Book>().Property(b => b.Code).HasMaxLength(12);
      modelBuilder.Entity<Book>().Property(b => b.Edition).HasMaxLength(32);
      modelBuilder.Entity<Author>().HasMany(a => a.Books).WithMany(b => b.Authors)
         .UsingEntity<Dictionary<string, object>>(
            right => right.HasOne<Book>().WithMany().HasForeignKey("book_code", "book_edition"),
            left => left.HasOne<Author>().WithMany().HasForeignKey("author_ref"),
            join => join.ToTable("AuthorBooks"));
   }
}

public sealed class Author
{
   public int Id { get; set; }
   public string Name { get; set; } = string.Empty;
   public ICollection<Book> Books { get; } = new List<Book>();
}

public sealed class Book
{
   public string Code { get; set; } = string.Empty;
   public string Edition { get; set; } = string.Empty;
   public ICollection<Author> Authors { get; } = new List<Author>();
}

public sealed class CatalogContextFactory : IDesignTimeDbContextFactory<CatalogContext>
{
   public CatalogContext CreateDbContext(string[] args) => new(new DbContextOptions<CatalogContext>());
}
