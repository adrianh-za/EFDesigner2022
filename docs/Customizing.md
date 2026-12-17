# Customizing Code Generation

Easy code customization was a design goal with this tool. There are two levels, 
and you can choose which one is best depending on your needs.

## Partial Classes

Easiest is to simply extend the custom code by implementing partial classes. Use these
to add any methods to the generated classes you need; they'll be untouched if the model is 
later regenerated.

The generated code also creates partial methods at locations that have historically shown themselves to be common
places for extension. Those are:

   - **Your DbContext-derived class**
     - `CustomInit` - Runs in the constructor of your database context. This is called in each constructor, so should hold common setup code for your context no matter how it's constructed.
     - `OnModelCreatingImpl` - Runs before the code that creates the model in memory.
     - `OnModelCreatedImpl` - Runs after the code that creates the model in memory.
     - `OnBeforeChangesSaved` - Runs before `SaveChanges` processing. Put code here that does common things you want done before any objects are saved (update timestamps, etc. )
     - `OnAfterChangesSaved` - Runs after `SaveChanges` processing. Put code here that does common things you want done after objects are saved. Note that new objects will have ID values at this point, if you have database-generated IDs in play.
   - **Each persistent entity**
     - `Init` - Runs in the object's constructor. Here is where you can add custom constructor behavior, since the constructor itself is generated to ensure the proper containers are created, required parameters are validated, etc.

Note that, if you typically override `SaveChanges` to do custom processing, that override is already generated for you and does some work. 
If this doesn't suit you, you can always put a copy of the appropriate `.ttinclude` file into your project and remove that bit. 

Remember that partial methods, if not implemented, don't generate IL and therefore don't have
any performance overhead, so they're an excellent means of optional behavior injection.

## Replacing the T4 Templates

You can easily replace the T4 templates installed with the extension either globally or on a project-by-project basis.
The trick (thanks Microsoft!) is finding them.

The designer is installed in the all-user extension location, typically

```
C:\Program Files (x86)\Microsoft Visual Studio\2019\Enterprise\Common7\IDE\Extensions
```

(Note that my installation has the `Enterprise` folder in its path; that's because I happen to be using
Visual Studio Enterprise. If you don't, you'll have a slightly different path.)

The fun begins when you get to that Extensions directory ... each extension is installed in a 
unique folder with a random (pseudo-random?) name. The easiest thing to do is to hunt for <code>EFDesigner.ttinclude</code>
starting in the Extensions folder.

When you find it, you'll see five .ttinclude files there:
<table>
<thead>
<tr><th valign="top"><b>File</b></th><th valign="top"><b>Description</b></th></tr>
</thead>
<tbody>
<tr><td valign="top"><code style="background-color: transparent;">EFDesigner.ttinclude</code></td><td valign="top">Code useful to all flavors of Entity Framework. Also contains code to write the entities and enumerations.</td></tr>
<tr><td valign="top"><code style="background-color: transparent;">EF6Designer.ttinclude</code></td><td valign="top">Writes the EF6 DbContext, database initializer and migration configuration. Any code that only works with EF6 is defined here. </td></tr>
<tr><td valign="top"><code style="background-color: transparent;">EFCoreDesigner.ttinclude</code></td><td valign="top">Same as above, but for EF Core v2 instead.</td></tr>
<tr><td valign="top"><code style="background-color: transparent;">MultipleOutputHelper.ttinclude</code></td><td valign="top">Code to create more than one output file, since T4 usually doesn't do that. You probably won't mess with this.</td></tr>
<tr><td valign="top"><code style="background-color: transparent;">VSIntegration.ttinclude</code></td><td valign="top">Code to talk to Visual Studio so we can add project items, etc. You probably won't mess with this either.</td></tr>
</tbody>
</table>

Decide what you want to replace and copy the file into the folder containing your .efmodel and .tt
files. Modify at will; the templating engine will find your local copy before it looks anywhere else.
That will customize the code generation for that project. If you want to globally change how code
is generated, edit the `.ttinclude` files directly in the install directory. Be aware, though, that
updates will overwrite those files, and you'll have to go through the excercise of editing them whenever
you install a newer version of the designer. (If you feel strongly that you have a really good
improvement,  you can always submit it as a pull request!)

For code generation from the T4, the flow of events starts at the `[Model Name].tt` file in your
project. Its template directives tell it to include the five templates listed above and then,
based on the Entity Framework type specified, call one of two entry points.

You'll notice that these aren't your standard T4 templates, where the bulk of the file is text
to be output. Rather, they're like scripting libraries. That's on purpose -- a design goal was
to allow the generation to be customizable but, at the same time, understandable to the average
programmer. A group of function calls is easier to read, IMHO, than your everyday T4 template,
so that's what we have.

The templating engine works through the model, pulling together all the code in memory. It isn't
until the call to `manager.Process(true)` at the end that the files are generated. So any customizations
to the process should come before that call.

### Customizing Designer Behavior

Beginning with v1.1, the designer can be extended using Microsoft's [Managed Extensibility Framework](https://docs.microsoft.com/en-us/dotnet/framework/mef/index)
so that you can modify not just the output generating via the T4 templates, but the designer behavior itself.
Microsoft has a nice writeup on how to [write MEF extensions](https://docs.microsoft.com/en-us/visualstudio/modeling/extend-your-dsl-by-using-mef) 
for domain-specific languages that applies not only to the designer but any Visual Studio DSL ... please see that documentation for details.

### Line Endings in Generated Files

The model's **Generated File Line Endings** property (CRLF by default) sets the line endings the templates
write. Git can still change them: with `* text=auto` in `.gitattributes`, or `core.autocrlf` set, Git stores
text files with LF and checks them out with the platform's line endings, so the bytes in your working tree
may differ from what the designer wrote. If you need exact line endings in the working tree, add a rule for
the generated files, for example `*.generated.cs text eol=lf`, to match the model setting.

### Generated File Headers

The model's **Generated File Header** property sets the comment block at the top of each generated C# file.
The standard header links to EFDesignerPlus and credits Michael Sawczyn.

| Value | Header |
| --- | --- |
| WithoutVersion | The standard header without a version number. New models use it, so a designer upgrade doesn't change every generated file. |
| WithVersion | The standard header with the designer version after the product name. It is refreshed on every regeneration. |
| None | No header. A recognized header (a `// <auto-generated>` comment block at the top) is removed on regeneration. |
| Preserve | Keeps the header each existing file already has, including its version, and keeps headerless files headerless. New files get the standard header without a version. Models saved before 5.0.0.6 use it, so regenerating them or upgrading the designer causes no header-only Git diffs. |

The header is applied when files are written, so project-local `.tt` files that still write their own
header lines get the selected header instead. Lines a template writes after its header comment, such as
`#pragma` directives, are kept. Hand-written files such as `*.Custom.cs` partials are never touched.

### Default Values

For string and char properties, an **Initial Value** wrapped in quotes is used as the C# literal you typed,
escapes included (`"tab\there"` is a tab). An unquoted value is plain text and is escaped for you, so
`C:\temp` stays a backslash. `DateTime.UtcNow` and `DateTime.Now` also become a database default that matches
the provider at run time (for example `SYSUTCDATETIME()` on SQL Server and `CURRENT_TIMESTAMP` on SQLite).

### Join Column Names

When you name just one end of a unidirectional many-to-many join, the blank end uses the EF Core convention.
The generator prefixes the key name with the navigation or class name if needed. It compares the prefix
without regard to case. For example, the blank end for a `Team` class with a `teamId` key keeps `teamId`.

### Foreign Key Column Names

On a bidirectional association, **End2 Foreign Key Column Name** names the dependent's foreign key columns, in key order.
Since 4.2.9.2 the names apply to the foreign key itself. Earlier versions handled them differently, so the first
migration after regenerating a model from 4.2.9.1 or earlier can change the schema. This applies to EF Core 5
and later, and only to associations whose column names differ from EF Core's default foreign key names.

- **Drawn from the many end.** Earlier versions ignored the names. The migration renames the foreign key
  columns and their index, which keeps the data.
- **Drawn from the one end, with foreign key properties named in the model.** For a value-type key such as
  `int` or `Guid`, earlier versions' generated code threw an exception when the context was first used, so no
  database has the old schema. For a reference-type key such as `string`, the names already applied and there
  is no migration.
- **Drawn from the one end, with shadow foreign keys.** Earlier versions added the names as an extra column and
  left the foreign key in its default column, such as `OwnerId`. For a composite key, the migration drops the
  extra column and renames the foreign key columns. For a single-column key, it drops the real foreign key column
  and reuses the extra column, which loses the relationship data. If the table has rows, adding the
  foreign key constraint or making the column `NOT NULL` can also fail.

For a single-column key, edit the migration before applying it. Replace its `DropColumn` of the default
column and its `AlterColumn` of the configured column with a `DropColumn` of the configured column, then a
`RenameColumn` from the default name to the configured one. Keep the operations that drop and recreate the
foreign key and index. For a `Pet` with a configured column `OwnerRef`:

```csharp
migrationBuilder.DropForeignKey(name: "FK_Pet_Owner_OwnerId", table: "Pet");
migrationBuilder.DropIndex(name: "IX_Pet_OwnerId", table: "Pet");
// The extra column only ever held default values.
migrationBuilder.DropColumn(name: "OwnerRef", table: "Pet");
migrationBuilder.RenameColumn(name: "OwnerId", table: "Pet", newName: "OwnerRef");
migrationBuilder.CreateIndex(name: "IX_Pet_OwnerRef", table: "Pet", column: "OwnerRef");
migrationBuilder.AddForeignKey(name: "FK_Pet_Owner_OwnerRef", table: "Pet", column: "OwnerRef",
                               principalTable: "Owner", principalColumn: "Id");
```

Edit `Down` the same way, so a rollback keeps the data: rename `OwnerRef` back to `OwnerId` instead of
dropping it, and add the extra `OwnerRef` column back as the old model had it.

### Required Relationships

**Enforce Required One-to-One Relationships**, previously **Enforce Required Relationships**, applies
to one-to-one associations with a required principal (multiplicity 1). **Enforce Required Many-to-One
Relationships** applies to bidirectional many-to-one associations drawn from the many end. Both
settings make a covered relationship's foreign key non-nullable when the principal is required.

For those required mappings, Default blocks deletion of a principal with dependents. EF Core 2 uses
`DeleteBehavior.Restrict`. EF Core 3 and later use `DeleteBehavior.NoAction`. With many-to-one
enforcement enabled, an optional principal keeps its existing foreign-key requiredness and Default
behavior, and explicit delete actions such as Cascade and None apply. Many-to-one associations
drawn from the one end and unidirectional many-to-ones keep their existing delete behavior.

New models enable both settings. An existing model keeps its one-to-one setting and its many-to-one
mappings when you open it in 5.0.0.1. To change its many-to-one mappings, enable the new setting
explicitly and review the resulting migration before applying it.

- For relationships that become required, the foreign key columns become `NOT NULL`. Give any dependent
  rows with `NULL` foreign keys a principal or remove them before applying the migration.
- For newly required relationships using Default, deletion of a principal with dependents is blocked.
  Previously, EF Core could set a loaded dependent's nullable foreign key to `NULL`.
- Review foreign key constraints for optional many-to-ones with explicit delete actions. On EF Core 5
  and later, enabling the setting for a relationship configured as Cascade changes the mapping from
  `ClientSetNull` to `Cascade`. Once the migration adds an `ON DELETE CASCADE` constraint, deleting
  the principal also deletes its dependents in the database.

### Next Step 
[Contributing](Development)
