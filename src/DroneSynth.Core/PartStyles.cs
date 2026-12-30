namespace DroneSynth.Core;

/// <summary>A way for Random to write a part.</summary>
public sealed record PartStyle(string Name, string About)
{
    // The makers go by these places. Settings remember the names.
    public static readonly PartStyle[] Bass =
    [
        new("With the kick", "Lands with the kick drum"), new("Root notes", "The main note, every beat"), new("Held root", "One long note for each chord"),
        new("Root and fifth", "Swings between two notes"), new("Octaves", "Low and high, like disco"), new("Walking", "Steps along to the next chord"),
        new("Driving eighths", "Steady and quick, like rock"), new("Broken chords", "The chord's notes one by one"), new("Funky", "Off the beat, with gaps"),
        new("Pedal", "Stays on the home note"),
        new("Boogie", "Up the chord and back, like a piano's left hand"), new("Gallop", "Long, short, short"), new("Between the beats", "Answers a kick on every beat"),
        new("Rolling", "Three quick notes after each beat, like trance"), new("Tumbao", "Leans into the next chord, like salsa"), new("Reggae", "Heavy, with holes in it"),
        new("Threes", "Groups of three that roll over the beat"), new("Sixteenths", "Quick and even, like synthwave"), new("Slap", "Low notes and popping octaves"),
    ];
    public static readonly PartStyle[] Lead =
    [
        new("Melody", "An idea that returns and comes to rest"), new("Riff", "One short idea, over and over"), new("Question, answer", "Every second bar replies"),
        new("Arpeggio", "The chord's notes, up and down"), new("Fast runs", "Quick steps along the scale"), new("Long notes", "Slow and singing"),
        new("Sparse", "A few high notes with room around them"),
        new("Repeated notes", "Each note said more than once"), new("Zigzag", "Two steps up, one step down"), new("Falling", "From high to low in every bar"),
        new("Pushed", "Chord notes just off the beat"), new("Trills", "Flutters between neighbours"),
        new("Rising", "From low to high in every bar"), new("Octave jumps", "Each note, then the same one higher"), new("Over a drone", "A tune that keeps touching the home note"),
        new("Threes", "Chord notes in threes over the beat"),
    ];
    public static readonly PartStyle[] Chords =
    [
        new("Surprise me", "Any of the others"), new("Held", "Each lasts until the next"), new("Once a bar", "Struck, then fading"), new("On the beat", "Steady, like a piano in pop"),
        new("Offbeats", "Between the beats, like reggae"), new("Syncopated", "Pushes against the beat"), new("Eighths", "Quick and even"), new("Stutter", "Chopped into short bits"),
        new("Oom-pah", "Every beat but the first"), new("Backbeat", "On two and four"), new("Charleston", "One on the beat, one just before the third"),
        new("Montuno", "Rolling and syncopated, like salsa"), new("Double skank", "Two quick ones between the beats"), new("Gallop", "Long, short, short"),
        new("Threes", "Groups of three that roll over the beat"), new("Last beat", "One push into the next bar"),
    ];
    public static readonly PartStyle[] Beat =
    [
        new("Surprise me", "A new mix each time"), new("House", "Four on the floor"), new("Rock", "Straight and solid"), new("Hip-hop", "Laid back"),
        new("Trap", "Fast hats, slow snare"), new("Breakbeat", "Busy kick and snare"), new("Techno", "Hard and steady"), new("Half time", "Slow and heavy"),
        new("Reggae", "One drop"), new("Bossa nova", "Soft, with a rim click"), new("Afrobeat", "Rolling, with a bell"), new("March", "Snare all the way"),
        new("Disco", "Four on the floor, open hats"), new("Drum & bass", "Fast and broken"), new("Samba", "Carnival, all sixteenths"), new("Reggaeton", "The dembow"),
        new("Metal", "Double kick"), new("Ska", "Upbeat hats"), new("Cumbia", "A scraper that shuffles"), new("Garage", "Skips the third beat"),
    ];
    /// <summary>The styles for a synth line, or with -1 for the drums.</summary>
    public static PartStyle[] For(int line) => line switch { 0 => Bass, 1 => Lead, 2 => Chords, _ => Beat };
}
