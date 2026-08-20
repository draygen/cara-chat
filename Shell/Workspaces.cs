using System;
using System.Collections.Generic;
using CaraChat.Mvvm;

namespace CaraChat.Shell;

/// <summary>The navigable surfaces. Order is the order they appear in the rail.</summary>
public enum WorkspaceId
{
    Chat,
    Home,
    Jobs,
    Pipeline,
    Sources,
    Evidence,
    Resume,
    Files,
    Reports,
    Preferences,
    System,
}

/// <summary>
/// One row in the navigation rail.
///
/// <see cref="IsAvailable"/> is false for surfaces that are planned but not yet
/// built. They stay visible and disabled rather than being hidden: the shape of
/// the application is information the user should have, and a rail that grows
/// items between releases is more disorienting than one that shows what is
/// coming.
/// </summary>
public sealed class NavItem : ObservableObject
{
    public required WorkspaceId Id { get; init; }
    public required string Label { get; init; }
    public required string Glyph { get; init; }
    public string Hint { get; init; } = "";
    public bool IsAvailable { get; init; } = true;

    public string AutomationId => $"Nav{Id}";
    public string AutomationName => IsAvailable
        ? $"{Label} workspace"
        : $"{Label} workspace, not available yet";

    public double LabelOpacity => IsAvailable ? 1.0 : 0.38;

    public static IReadOnlyList<NavItem> Default() => new[]
    {
        new NavItem { Id = WorkspaceId.Chat, Label = "Chat", Glyph = "\uE8BD",
                      Hint = "Talk to Cara" },
        new NavItem { Id = WorkspaceId.Home, Label = "Home", Glyph = "\uE80F",
                      Hint = "Career command center", IsAvailable = true },
        new NavItem { Id = WorkspaceId.Jobs, Label = "Jobs", Glyph = "\uE71D",
                      Hint = "Browse and filter the inventory", IsAvailable = true },
        new NavItem { Id = WorkspaceId.Pipeline, Label = "Pipeline", Glyph = "\uE9D5",
                      Hint = "Applications by stage", IsAvailable = true },
        new NavItem { Id = WorkspaceId.Sources, Label = "Sources", Glyph = "\uE968",
                      Hint = "Discovery and ingestion health", IsAvailable = true },
        new NavItem { Id = WorkspaceId.Evidence, Label = "Evidence", Glyph = "\uE9D9",
                      Hint = "Why Cara believes what it believes", IsAvailable = true },
        new NavItem { Id = WorkspaceId.Resume, Label = "Resume", Glyph = "\uE8A5",
                      Hint = "Master and tailored versions", IsAvailable = false },
        new NavItem { Id = WorkspaceId.Files, Label = "Files", Glyph = "\uE8E5",
                      Hint = "Import documents and postings", IsAvailable = false },
        new NavItem { Id = WorkspaceId.Reports, Label = "Reports", Glyph = "\uE9F9",
                      Hint = "Opportunity and coverage reports", IsAvailable = false },
        new NavItem { Id = WorkspaceId.Preferences, Label = "Preferences", Glyph = "\uE713",
                      Hint = "What you are looking for", IsAvailable = true },
        new NavItem { Id = WorkspaceId.System, Label = "System", Glyph = "\uE9D2",
                      Hint = "Health, workers and audit", IsAvailable = true },
    };

}
