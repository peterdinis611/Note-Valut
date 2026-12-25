using NoteValut.Application.Common;

namespace NoteValut.Domain.Tests;

public class SqlDumpTests
{
    [Fact]
    public void Parse_reads_sqlite_tables_rows_and_inline_keys()
    {
        var dump = SqlDump.Parse("""
            CREATE TABLE customers (
              id INTEGER PRIMARY KEY,
              name TEXT NOT NULL
            );
            CREATE TABLE orders (
              id INTEGER PRIMARY KEY,
              customer_id INTEGER REFERENCES customers(id),
              total REAL,
              placed DATE
            );
            INSERT INTO customers (id, name) VALUES (1, 'Ada'), (2, 'Linus');
            INSERT INTO orders VALUES (10, 1, 42.5, '2026-12-24');
            """);

        Assert.Equal(2, dump.Tables.Count);
        var customers = dump.Tables.Single(table => table.Name == "customers");
        Assert.Equal("id", customers.PrimaryKey);
        Assert.Equal(2, customers.Rows.Count);
        Assert.Equal("Ada", customers.Rows[0][1]);

        var orders = dump.Tables.Single(table => table.Name == "orders");
        Assert.Contains(orders.ForeignKeys, key => key.Column == "customer_id" && key.TargetTable == "customers");
        Assert.Equal("number", orders.Columns.Single(column => column.Name == "total").Kind);
        Assert.Equal("date", orders.Columns.Single(column => column.Name == "placed").Kind);
        Assert.Equal("42.5", orders.Rows[0][2]);
    }

    [Fact]
    public void Parse_reads_mysql_backticks_and_table_foreign_keys()
    {
        var dump = SqlDump.Parse("""
            CREATE TABLE `authors` (
              `id` int NOT NULL,
              `name` varchar(80) DEFAULT NULL,
              PRIMARY KEY (`id`)
            ) ENGINE=InnoDB;
            CREATE TABLE `books` (
              `id` int NOT NULL,
              `author_id` int DEFAULT NULL,
              `title` varchar(120) NOT NULL,
              PRIMARY KEY (`id`),
              KEY `author_id` (`author_id`),
              CONSTRAINT `books_ibfk_1` FOREIGN KEY (`author_id`) REFERENCES `authors` (`id`)
            );
            INSERT INTO `authors` VALUES (1,'Ursula');
            INSERT INTO `books` (`id`, `title`, `author_id`) VALUES (7, 'Earthsea', 1);
            """);

        var books = dump.Tables.Single(table => table.Name == "books");
        Assert.Equal("id", books.PrimaryKey);
        Assert.Contains(books.ForeignKeys, key => key.Column == "author_id" && key.TargetTable == "authors" && key.TargetColumn == "id");
        Assert.Equal("Earthsea", books.Rows[0][2]);
        Assert.Equal("1", books.Rows[0][1]);
    }

    [Fact]
    public void Parse_reads_postgres_quotes_and_alter_foreign_keys()
    {
        var dump = SqlDump.Parse("""
            CREATE TABLE "public"."teams" (
              "id" uuid NOT NULL,
              "name" text,
              PRIMARY KEY ("id")
            );
            CREATE TABLE "public"."people" (
              "id" uuid NOT NULL,
              "team_id" uuid,
              "active" boolean,
              PRIMARY KEY ("id")
            );
            ALTER TABLE ONLY "public"."people"
              ADD CONSTRAINT "people_team_id_fkey" FOREIGN KEY ("team_id") REFERENCES "public"."teams"("id");
            INSERT INTO "public"."teams" ("id", "name") VALUES ('a1', 'Vault');
            INSERT INTO "public"."people" VALUES ('p1', 'a1', true);
            """);

        Assert.Equal(2, dump.Tables.Count);
        var people = dump.Tables.Single(table => table.Name == "people");
        Assert.Contains(people.ForeignKeys, key => key.Column == "team_id" && key.TargetTable == "teams");
        Assert.Equal("checkbox", people.Columns.Single(column => column.Name == "active").Kind);
        Assert.Equal("true", people.Rows[0][2]);
    }

    [Fact]
    public void Parse_ignores_comments_and_does_not_treat_drop_as_schema()
    {
        var dump = SqlDump.Parse("""
            -- setup
            DROP TABLE leftover;
            /* block */
            CREATE TABLE notes (id INTEGER PRIMARY KEY, body TEXT);
            INSERT INTO notes VALUES (1, 'it''s fine');
            """);

        var notes = Assert.Single(dump.Tables);
        Assert.Equal("notes", notes.Name);
        Assert.Equal("it's fine", notes.Rows[0][1]);
    }
}
