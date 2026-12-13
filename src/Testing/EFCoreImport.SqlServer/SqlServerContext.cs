using Microsoft.EntityFrameworkCore;

namespace SqlServerImport;

public class Row
{
   public int Id { get; set; }
   public string Name { get; set; } = string.Empty;
}

public class SqlServerContext : DbContext
{
   public SqlServerContext(DbContextOptions<SqlServerContext> options) : base(options) { }

   public DbSet<Row> Rows => Set<Row>();

   // The importer only reads model metadata, so it never connects to this server.
   protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
   {
      if (!optionsBuilder.IsConfigured)
         optionsBuilder.UseSqlServer("Server=localhost;Database=EFDesignerImport;Integrated Security=true;TrustServerCertificate=true");
   }
}
