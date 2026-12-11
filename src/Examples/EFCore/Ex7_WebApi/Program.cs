using Ex1_ModelPerson;
using Ex7_WebApi;

using Microsoft.EntityFrameworkCore;

if (args is ["--sqlserver-smoke"])
{
   if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("EFDESIGNER_SQLSERVER")))
      throw new InvalidOperationException("Set EFDESIGNER_SQLSERVER to a disposable, migrated database.");

   await using var db = new CatalogContext(new DbContextOptions<CatalogContext>());
   var author = new Author { Name = Guid.NewGuid().ToString() };
   author.Books.Add(new Book { Code = "EFD", Edition = Guid.NewGuid().ToString("N") });
   db.Authors.Add(author);
   await db.SaveChangesAsync();
   db.ChangeTracker.Clear();

   var saved = await db.Authors.Include(a => a.Books).SingleAsync(a => a.Id == author.Id);
   if (saved.Name != author.Name || saved.Books.Single().Code != "EFD")
      throw new InvalidOperationException("SQL Server write/read verification failed.");
   return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<PersonModel>();
var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
   await scope.ServiceProvider.GetRequiredService<PersonModel>().Database.EnsureCreatedAsync();
}

app.MapGet("/people", (PersonModel db) => db.People.OrderBy(person => person.Id).ToListAsync());
app.MapPost("/people", async (Person person, PersonModel db) =>
{
   db.People.Add(person);
   await db.SaveChangesAsync();
   return Results.Created($"/people/{person.Id}", person);
});
app.MapGet("/people/{id:long}", async (long id, PersonModel db) =>
   await db.People.FindAsync(id) is { } person ? Results.Ok(person) : Results.NotFound());

await app.RunAsync();
