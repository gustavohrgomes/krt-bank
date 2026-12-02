using KrtBank.Accounts.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KrtBank.Accounts.Infrastructure.Persistence;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    /// <summary>Unique index on the CPF. Its violation (23505) is translated to <c>account.cpf_already_registered</c>.</summary>
    public const string CpfUniqueIndex = "ux_accounts_cpf";

    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(a => a.HolderName)
            .HasColumnName("holder_name")
            .HasMaxLength(HolderName.MaxLength)
            .HasConversion(name => name.Value, value => HolderName.Create(value))
            .IsRequired();

        builder.Property(a => a.Cpf)
            .HasColumnName("cpf")
            .HasMaxLength(11)
            .IsFixedLength()
            .HasConversion(cpf => cpf.Value, value => Cpf.Create(value))
            .IsRequired();
        builder.HasIndex(a => a.Cpf).IsUnique().HasDatabaseName(CpfUniqueIndex);

        builder.Property(a => a.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(a => a.CreatedAt).HasColumnName("created_at");
        builder.Property(a => a.UpdatedAt).HasColumnName("updated_at");

        // Bumped by the aggregate on every effective change; EF adds it to the UPDATE's WHERE.
        builder.Property(a => a.Version).HasColumnName("version").IsConcurrencyToken();

        builder.Ignore(a => a.DomainEvents);

        // Logical deletion: a Removed Account is invisible to every read and to the write-side load.
        // Only ExistsByCpf ignores this filter (a Removed Account keeps its CPF).
        builder.Property(a => a.RemovedAt).HasColumnName("removed_at");
        builder.HasQueryFilter(a => a.RemovedAt == null);
    }
}
