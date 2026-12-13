using System.Collections.Generic;
using System.Data.Entity;

namespace EF6Import
{
   public class ImportContext : DbContext
   {
      public ImportContext() : base("name=ImportContext") { }
      public ImportContext(string nameOrConnectionString) : base(nameOrConnectionString) { }

      public DbSet<Customer> Customers { get; set; }
      public DbSet<Order> Orders { get; set; }
      public DbSet<Product> Products { get; set; }

      protected override void OnModelCreating(DbModelBuilder modelBuilder)
      {
         modelBuilder.Entity<Customer>().ToTable("Customers");
         modelBuilder.Entity<Order>().ToTable("Orders");
         modelBuilder.Entity<Product>().ToTable("Products");

         modelBuilder.Entity<Order>()
                     .HasRequired(order => order.Customer)
                     .WithMany(customer => customer.Orders)
                     .HasForeignKey(order => order.CustomerId);

         modelBuilder.Entity<Order>()
                     .HasMany(order => order.Products)
                     .WithMany(product => product.Orders)
                     .Map(join => join.ToTable("OrderProducts").MapLeftKey("OrderId").MapRightKey("ProductId"));
      }
   }

   public enum OrderStatus
   {
      Placed,
      Shipped
   }

   public class Customer
   {
      public int Id { get; set; }
      public string Name { get; set; }
      public virtual ICollection<Order> Orders { get; set; } = new List<Order>();
   }

   public class Order
   {
      public int Id { get; set; }
      public OrderStatus? Status { get; set; }
      public int CustomerId { get; set; }
      public virtual Customer Customer { get; set; }
      public virtual ICollection<Product> Products { get; set; } = new List<Product>();
   }

   public class Product
   {
      public int Id { get; set; }
      public string Name { get; set; }
      public virtual ICollection<Order> Orders { get; set; } = new List<Order>();
   }
}
