using AafjIgoAtelier.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AafjIgoAtelier.Web.Data;

public class AtelierDbContext(DbContextOptions<AtelierDbContext> options) : DbContext(options)
{
    public DbSet<Eleve> Eleves => Set<Eleve>();
    public DbSet<Seance> Seances => Set<Seance>();
    public DbSet<Presence> Presences => Set<Presence>();
    public DbSet<Partie> Parties => Set<Partie>();
    public DbSet<Utilisateur> Utilisateurs => Set<Utilisateur>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Eleve>(e =>
        {
            e.Property(x => x.Nom).HasMaxLength(100).IsRequired();
            e.Property(x => x.Prenom).HasMaxLength(100).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.Niveau).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.AnneeInscription, x.RangInscription }).IsUnique();
            e.HasIndex(x => new { x.Nom, x.Prenom });
            e.Ignore(x => x.Identifiant);
            e.Ignore(x => x.Classe);
            e.Ignore(x => x.Grade);
            e.Ignore(x => x.NomComplet);
        });

        b.Entity<Seance>(e =>
        {
            e.Property(x => x.Theme).HasMaxLength(200);
            e.Property(x => x.Lieu).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(4000);
            e.Property(x => x.CreePar).HasMaxLength(256);
            e.HasIndex(x => x.Date);
        });

        b.Entity<Presence>(e =>
        {
            e.HasKey(x => new { x.SeanceId, x.EleveId });
            e.HasOne(x => x.Seance).WithMany(s => s.Presences).HasForeignKey(x => x.SeanceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Eleve).WithMany(s => s.Presences).HasForeignKey(x => x.EleveId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Partie>(e =>
        {
            e.Property(x => x.Resultat).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Commentaire).HasMaxLength(1000);
            e.Property(x => x.EnregistrePar).HasMaxLength(256);
            e.HasOne(x => x.Noir).WithMany().HasForeignKey(x => x.NoirId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Blanc).WithMany().HasForeignKey(x => x.BlancId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Seance).WithMany(s => s.Parties).HasForeignKey(x => x.SeanceId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.Date);
            e.Ignore(x => x.ScoreNoir);
        });

        b.Entity<Utilisateur>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.NomAffiche).HasMaxLength(200);
            e.Property(x => x.CreePar).HasMaxLength(256);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(40);
            e.HasIndex(x => x.Email).IsUnique();
        });
    }
}
