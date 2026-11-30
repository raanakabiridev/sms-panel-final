using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SmsPanel.Domain;

namespace SmsPanel.Persistence;

public sealed class PanelDb(DbContextOptions<PanelDb> options) : DbContext(options)
{
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshSession> Sessions => Set<RefreshSession>();
    public DbSet<CatalogEntry> Catalog => Set<CatalogEntry>();
    public DbSet<Audience> Audiences => Set<Audience>();
    public DbSet<Template> Templates => Set<Template>();
    public DbSet<Provider> Providers => Set<Provider>();
    public DbSet<SendingPlan> Plans => Set<SendingPlan>();
    public DbSet<PlanTag> PlanTags => Set<PlanTag>();
    public DbSet<Spreadsheet> Spreadsheets => Set<Spreadsheet>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<PanelActivity> Activities => Set<PanelActivity>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.AddInboxStateEntity(e => e.ToTable("ML_InboxState"));
        b.AddOutboxMessageEntity(e => e.ToTable("ML_OutboxMessage"));
        b.AddOutboxStateEntity(e => e.ToTable("ML_OutboxState"));

        b.Entity<Department>(e => { e.ToTable("ML_Departments"); e.Property(x => x.Title).HasMaxLength(160); });
        b.Entity<User>(e => {
            e.ToTable("ML_Users"); e.HasIndex(x => x.Phone).IsUnique();
            e.Property(x => x.Phone).HasMaxLength(16); e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Role).HasMaxLength(16);
        });
        b.Entity<RefreshSession>(e => {
            e.ToTable("ML_RefreshSessions"); e.Property(x => x.Hash).HasMaxLength(64);
            e.HasIndex(x => x.Hash).IsUnique(); e.HasIndex(x => x.ExpiresAt);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        });
        b.Entity<CatalogEntry>(e => {
            e.ToTable("ML_Catalog"); e.Property(x => x.Kind).HasMaxLength(24);
            e.Property(x => x.Nature).HasMaxLength(16); e.HasIndex(x => new { x.Kind, x.DepartmentId, x.Id });
            e.HasIndex(x => new { x.Kind, x.Id });
        });
        b.Entity<Audience>().ToTable("ML_Audiences");
        b.Entity<Template>(e => {
            e.ToTable("ML_Templates");
            e.HasOne<CatalogEntry>().WithMany().HasForeignKey(x => x.MessageTypeId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Provider>().ToTable("ML_Providers");
        b.Entity<Spreadsheet>().ToTable("ML_Spreadsheets");
        b.Entity<PlanTag>(e =>
        {
            e.ToTable("ML_PlanTags");
            e.HasKey(x => new { x.PlanId, x.TagId });
            e.HasIndex(x => new { x.TagId, x.PlanId });
            e.HasOne<SendingPlan>().WithMany().HasForeignKey(x => x.PlanId);
            e.HasOne<CatalogEntry>().WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SendingPlan>(e => {
            e.ToTable("ML_Plans"); e.Property(x => x.Nature).HasMaxLength(16);
            e.Property(x => x.Source).HasMaxLength(16); e.Property(x => x.Schedule).HasMaxLength(16);
            e.Property(x => x.Status).HasMaxLength(24); e.HasIndex(x => new { x.Active, x.NextAt });
        });
        b.Entity<Message>(e => {
            e.ToTable("ML_Messages"); e.Property(x => x.DedupKey).HasMaxLength(64);
            e.Property(x => x.Phone).HasMaxLength(16); e.Property(x => x.Nature).HasMaxLength(16);
            e.Property(x => x.Status).HasMaxLength(24); e.Property(x => x.ProviderReference).HasMaxLength(200);
            e.HasIndex(x => new { x.DepartmentId, x.DedupKey }).IsUnique();
            e.HasIndex(x => new { x.Status, x.Id });
            e.HasIndex(x => new { x.Status, x.StartedAt });
            e.HasIndex(x => new { x.DepartmentId, x.Phone, x.Id });
            e.HasIndex(x => new { x.PlanId, x.Phone, x.Status });
            e.HasOne<Provider>().WithMany().HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SendingPlan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PanelActivity>(e => {
            e.ToTable("ML_Activities"); e.Property(x => x.Operation).HasMaxLength(64);
            e.Property(x => x.Outcome).HasMaxLength(32); e.Property(x => x.CorrelationId).HasMaxLength(128);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.DepartmentId, x.Operation, x.Id });
        });
        foreach (var type in b.Model.GetEntityTypes().Where(x => typeof(IScoped).IsAssignableFrom(x.ClrType)))
        {
            b.Entity(type.ClrType).HasIndex("DepartmentId", "Id").IsDescending(false, true);
            b.Entity(type.ClrType).HasOne(typeof(Department)).WithMany().HasForeignKey("DepartmentId").OnDelete(DeleteBehavior.Restrict);
            if (type.FindProperty("Title") is not null) b.Entity(type.ClrType).Property("Title").HasMaxLength(160);
        }
        b.Entity<Spreadsheet>().HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId);


    }
}

public sealed class PanelDbFactory : IDesignTimeDbContextFactory<PanelDb>
{
    public PanelDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<PanelDb>()
        .UseSqlServer(Environment.GetEnvironmentVariable("ConnectionStrings__Panel") ??
            "Server=localhost;Database=SmsPanel;Integrated Security=true;TrustServerCertificate=true", s => s.MigrationsHistoryTable("ML_MigrationsHistory")).Options);
}
