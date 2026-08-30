using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Goals;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> entity)
    {
        entity.HasKey(goal => goal.Id);
        entity.HasIndex(goal => new { goal.OwnerUserId, goal.IsArchived, goal.Priority });
        entity.Property(goal => goal.Name).IsRequired().HasMaxLength(300);
        entity.Property(goal => goal.Description).HasMaxLength(2000);
        entity.Property(goal => goal.ScopeType).IsRequired().HasMaxLength(30);
        entity.HasMany(goal => goal.Steps).WithOne(step => step.Goal).HasForeignKey(step => step.GoalId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GoalStepConfiguration : IEntityTypeConfiguration<GoalStep>
{
    public void Configure(EntityTypeBuilder<GoalStep> entity)
    {
        entity.HasKey(step => step.Id);
        entity.HasIndex(step => new { step.GoalId, step.SortOrder }).IsUnique();
        entity.Property(step => step.Name).IsRequired().HasMaxLength(300);
        entity.Property(step => step.Description).HasMaxLength(2000);
        entity.Property(step => step.Status).IsRequired().HasMaxLength(30);
        entity.HasOne(step => step.ResetRule).WithMany().HasForeignKey(step => step.ResetRuleId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class RequirementConfiguration : IEntityTypeConfiguration<Requirement>
{
    public void Configure(EntityTypeBuilder<Requirement> entity)
    {
        entity.HasKey(requirement => requirement.Id);
        entity.HasIndex(requirement => new { requirement.GoalStepId, requirement.GroupKey });
        entity.Property(requirement => requirement.GroupKey).IsRequired().HasMaxLength(50);
        entity.Property(requirement => requirement.Kind).IsRequired().HasMaxLength(50);
        entity.Property(requirement => requirement.ReferenceType).HasMaxLength(50);
        entity.Property(requirement => requirement.ReferenceValue).HasMaxLength(500);
        entity.HasOne(requirement => requirement.GoalStep).WithMany(step => step.Requirements).HasForeignKey(requirement => requirement.GoalStepId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ActivityConfiguration : IEntityTypeConfiguration<Activity>
{
    public void Configure(EntityTypeBuilder<Activity> entity)
    {
        entity.HasKey(activity => activity.Id);
        entity.HasIndex(activity => new { activity.GoalStepId, activity.Status, activity.NextResetAt });
        entity.Property(activity => activity.Name).IsRequired().HasMaxLength(300);
        entity.Property(activity => activity.Description).HasMaxLength(2000);
        entity.Property(activity => activity.Status).IsRequired().HasMaxLength(30);
        entity.Property(activity => activity.ResetFrequency).HasMaxLength(30);
        entity.Property(activity => activity.SourceType).HasMaxLength(50);
        entity.Property(activity => activity.SourceId).HasMaxLength(200);
        entity.HasOne(activity => activity.GoalStep).WithMany(step => step.Activities).HasForeignKey(activity => activity.GoalStepId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ActivityCompletionConfiguration : IEntityTypeConfiguration<ActivityCompletion>
{
    public void Configure(EntityTypeBuilder<ActivityCompletion> entity)
    {
        entity.HasKey(completion => completion.Id);
        entity.HasIndex(completion => new { completion.OwnerUserId, completion.ActivityId, completion.CompletedAt });
        entity.Property(completion => completion.Action).IsRequired().HasMaxLength(30);
        entity.Property(completion => completion.Note).HasMaxLength(1000);
        entity.HasOne(completion => completion.Activity).WithMany(activity => activity.Completions).HasForeignKey(completion => completion.ActivityId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ResetRuleConfiguration : IEntityTypeConfiguration<ResetRule>
{
    public void Configure(EntityTypeBuilder<ResetRule> entity)
    {
        entity.HasKey(rule => rule.Id);
        entity.Property(rule => rule.Frequency).IsRequired().HasMaxLength(30);
        entity.Property(rule => rule.TimeZoneId).IsRequired().HasMaxLength(100);
    }
}
