using Microsoft.EntityFrameworkCore;

namespace Ex1_ModelPerson;

public partial class PersonModel
{
   partial void CustomInit(DbContextOptionsBuilder optionsBuilder)
   {
      if (!optionsBuilder.IsConfigured)
      {
         var dataSource = Environment.GetEnvironmentVariable("EFDESIGNER_SQLITE") ?? "efdesigner-sample.db";
         var connection = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = dataSource };
         optionsBuilder.UseSqlite(connection.ConnectionString);
      }
   }
}
