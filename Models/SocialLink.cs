namespace FileNest.Models;

/// <summary>A website shortcut: name, address, the letter shown on the button and its brand color.</summary>
public sealed record SocialLink(string Name, string Url, string Label, string Color);
