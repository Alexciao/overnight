// What the program says about itself, and how it reads a command line.
using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Text.RegularExpressions;

static partial class Program {
  // Every command with the options it takes. "=" means the option needs a value.
  static readonly string[] CardOptions = { "--screen=", "--id=", "--file=", "--run=", "--match=", "--every=" };
  static readonly Dictionary<string, string[]> Commands = new Dictionary<string, string[]> {
    { "start", new[] { "--only=", "--keep=", "--dim", "--hours=", "--as=" } },
    { "stop", new[] { "--lock", "--shutdown", "--dry-run", "--as=", "--all" } },
    { "status", new[] { "--json", "--as=" } },
    { "apply", new[] { "--dry-run", "--as=" } }, { "patch", new[] { "--dry-run", "--as=" } },
    { "show", CardOptions.Concat(new[] { "--as=" }).ToArray() },
    { "hide", new[] { "--all", "--as=" } },
    { "preview", CardOptions.Concat(new[] { "--out=" }).ToArray() },
    { "cards", new string[0] }, { "settings", new string[0] }, { "help", new string[0] },
    { "_cover", new[] { "--night=" } }, { "_panel", new[] { "--night=" } }, { "_recover", new string[0] }, { "_shutdown", new[] { "--seconds=", "--dry-run" } } };
  static readonly string[] TakesWords = { "show", "hide", "apply", "patch", "preview", "settings", "help" };

  static readonly Dictionary<string, string> Topics = new Dictionary<string, string> {
{ "", @"overnight - lets this PC work through the night behind dark, silent screens

  overnight start         screens black, sound and lights off
  overnight stop          everything back exactly as it was
  overnight status        what is dark now, and who is working

Your apps keep running. Moving the mouse, clicking or pressing a key also puts
everything back.

Common variations
  overnight start --keep sound       all of it, but leave the sound on
  overnight start --only sound       nothing but mute
  overnight stop --lock              put everything back, then lock the PC
  overnight stop --shutdown          put everything back, then shut down

Show something on the dark screens
  overnight show clock
  overnight show progress ""Trailer"" 40
  overnight show progress 55         the same card with a new value
  overnight hide progress

More help
  overnight help start | stop | show | apply | settings | agents
  overnight cards                    every kind of card you can show
  overnight help progress            one kind of card, with an example" },
{ "start", @"overnight start - make the PC dark and silent

  overnight start                    everything
  overnight start --keep sound       everything, but leave the sound alone
  overnight start --only screens     just dim the screens

  --only PARTS   do only these parts
  --keep PARTS   leave these parts alone
  --dim          dim the screens, but never turn one off
  --hours N      stop by itself after N hours (10 if not given, at most 48)
  --as NAME      who is working; see: overnight help agents

Parts, separated by commas
  cover          the black windows over everything
  screens        brightness: off if the PC can wake the screen again, else lowest
  sound          mute
  lights         the lights of the PC's case
  keyboard       its lights
  streamdeck     its brightness

The old values are saved first, so they come back even after a crash.
Without the cover you can keep using the PC: only ""overnight stop"" ends it then,
and screens are dimmed, never turned off.
To change what a plain start does: overnight help settings" },
{ "stop", @"overnight stop - put everything back exactly as it was

  overnight stop                     put everything back
  overnight stop --lock              then lock the PC
  overnight stop --shutdown          then shut down; a window gives you 60 seconds to cancel

  --dry-run      really put everything back, but only say what would come after
  --as NAME      end only this one's part; see: overnight help agents
  --all          end it for everyone who is working

It is safe at any time, also twice or after a crash. Anything that could not be
put back is named, and tried again at the next stop and the next sign-in." },
{ "status", @"overnight status - what is dark now, and who is working

Lists who is working, the cards on the screens, and every screen, sound device
and light with its value now and the value it will get back.

  --json         only your own part, in the shape that overnight apply reads
  --as NAME      whose part; see: overnight help agents" },
{ "apply", @"overnight apply - set everything at once from JSON

  overnight apply state.json         or: overnight apply -   (standard input)
  overnight status --json            the same shape, with how things are now

A complete example
  {
    ""hours"": 10,
    ""atEnd"": ""nothing"",
    ""dim"": true,
    ""keep"": [""streamdeck""],
    ""cards"": {
      ""list"": { ""title"": ""To do"", ""items"": [""[x] Build"", ""[60%] Test"", ""[ ] Upload""] },
      ""progress"": { ""title"": ""Render"", ""file"": ""render.log"", ""match"": ""(\\d+)%"" },
      ""clock"": { ""screen"": 2 },
      ""notes"": { ""kind"": ""text"", ""text"": ""Back at 8"" }
    }
  }

A part you name becomes exactly that: with cards, yours are these and no others, with
no old fields left. A part you leave out stays as it is. The same file twice changes
nothing. All of it is checked first; if anything is wrong, nothing changes.

  hours          stop by itself after this many hours from now
  atEnd          nothing, lock or shutdown: what your next overnight stop does
  dim            true or false     } as for overnight start; they count only
  keep, only     lists of parts    } when the dark mode begins
  cards          a name for each card. Without kind, the name is the kind.
                 Fields as in overnight help KIND, and screen, run, file, match, every;
                 dir is the folder for run and file (this one if not given)

It starts the dark mode if you have not started yet. It touches only your own part.
  --dry-run      only say what would change
  --as NAME      who you are; see: overnight help agents

To change one thing and leave the rest: overnight help patch" },
{ "patch", @"overnight patch - change only what you name, from JSON

  overnight patch change.json        or: overnight patch -   (standard input)

  { ""cards"": { ""progress"": { ""value"": 40 } } }       one field, all else stays
  { ""cards"": { ""progress"": { ""note"": null } } }      without this field
  { ""cards"": { ""progress"": null } }                  without this card
  { ""cards"": { ""usage"": {} } }                       one more card
  { ""atEnd"": ""lock"" }                              also hours

The shape is that of overnight apply, and it is checked in the same way. A new run,
file or kind clears the old fields of that card, except the title for run and file.
  --dry-run      only say what would change
  --as NAME      who you are; see: overnight help agents" },
{ "show", @"overnight show - put a card on the dark screens, or change one

  overnight show task ""Rendering the trailer"" note=""Scene 3 of 7""
  overnight show task note=""Scene 4 of 7""          changes only the note
  overnight hide task                              or: overnight hide --all
  overnight cards                                  every kind of card
  overnight help task                              the fields of one kind

What it says: field=value. Text without a name is the title or text, a bare number
is the value. An empty field=  clears it.

Place and size are automatic: lists get the most room, bars go along the bottom, and
a long list turns its pages by itself. On another screen: --screen 2, or --screen all.

Cards that keep themselves up to date
  --file FILE    follow the end of a file
  --run COMMAND  run this again and again, as in cmd, and show what it prints;
                 JSON fills several fields
  --match REGEX  take only the last match; (...) is the value, (?<note>...) fills a field
  --every N      seconds in between (5 for a file, 15 for a command, at least 2)
  A new file or command clears the old fields, except the title.

  overnight show progress ""Render"" --file render.log --match ""(\d+)%""

  --id NAME      a second card of the same kind; then use that name to change or hide it
  --as NAME      whose card it is; see: overnight help agents

To see how it looks without dark screens: overnight preview task ""Hello""" },
{ "hide", @"overnight hide - take cards away

  overnight hide task                one card, or several names
  overnight hide --all               all of yours; in your own terminal, everyone's
  --as NAME      whose cards; see: overnight help agents" },
{ "preview", @"overnight preview - make a picture of how the cards look

  overnight preview                  what is shown now
  overnight preview stat ""Tests passed"" 55      a card you want to try

Takes everything that ""overnight show"" takes, and prints where the picture is.
  --out FILE     save the picture here" },
{ "cards", @"overnight cards - every kind of card, and what is shown now

  overnight help progress            the fields of one kind, with an example" },
{ "settings", @"overnight settings - what a plain start does, and how large cards get

  overnight settings                 show them
  overnight settings keep=sound      never mute, unless a start asks with --only sound
  overnight settings keep=           leave nothing alone (the default)
  overnight settings dim=on          dim screens, never turn one off (default: off)
  overnight settings size=1.5        the largest size of cards: 1 can be read from a bed,
                                     2 is the default, 0.2 to 5" },
{ "agents", @"Several agents at once

Everyone who works has a name. The PC stays dark until the last one has stopped, and
a lock or shutdown asked for by one waits for the others.

  overnight start --as render
  overnight stop --as render

In Claude Code the session is the name, so --as is not needed: start, stop, show and
hide are about that session only. The variable OVERNIGHT_AS sets a name too.
In your own terminal there is no name, and ""overnight stop"" ends it for everyone.

A name counts for 10 hours (--hours N, at most 48) and never after a restart, so an
agent that died cannot keep the PC dark. Its cards go away with it." } };

  static int ShowHelp(string topic) {
    topic = topic.ToLowerInvariant(); if (topic == "screens" || topic == "parts") topic = "start"; if (topic == "agent" || topic == "names") topic = "agents";
    string t; if (Topics.TryGetValue(topic, out t)) { Console.WriteLine(t); return 0; }
    if (ComponentNames().Contains(topic)) { Console.WriteLine(topic + "\n  " + About(topic).Replace("\n", "\n  ") + "\n\nMore screens, and cards that update themselves: overnight help show"); return 0; }
    return Usage("there is no help about \"" + topic + "\"." + Guess(topic, Topics.Keys.Concat(ComponentNames())), ""); }

  // One line about the mistake and where to read more, not the whole manual.
  static int Usage(string why, string verb) { Console.Error.WriteLine("Error: " + why + "\nMore: overnight help" + (verb == "" ? "" : " " + verb)); return 1; }

  static string Guess(string word, IEnumerable<string> known) { var best = known.Where(k => k != "" && !k.StartsWith("_")).Select(k => new { k, d = Distance(word, k) }).OrderBy(x => x.d).FirstOrDefault(); return best != null && best.d <= Math.Max(1, word.Trim('-').Length / 3) ? " Did you mean " + best.k + "?" : ""; }
  static int Distance(string a, string b) { var d = Enumerable.Range(0, b.Length + 1).ToArray(); for (int i = 1; i <= a.Length; i++) { int last = d[0]; d[0] = i; for (int j = 1; j <= b.Length; j++) { int up = d[j]; d[j] = Math.Min(Math.Min(d[j], d[j - 1]) + 1, last + (a[i - 1] == b[j - 1] ? 0 : 1)); last = up; } } return d[b.Length]; }

  // Reads the options of one command. Returns what is wrong, or null.
  static string Read(string verb, string[] a, Dictionary<string, string> o, List<string> words) {
    var allowed = Commands[verb].Concat(new[] { "--fake", "--dir=" }).ToArray();
    for (int i = 1; i < a.Length; i++) {
      if (!a[i].StartsWith("--")) { if (TakesWords.Contains(verb)) { words.Add(a[i]); continue; }
        return "\"" + a[i] + "\" does not belong to " + verb + "." + (verb == "start" && Engine.Parts.Contains(a[i].ToLowerInvariant()) ? " Did you mean --only " + a[i] + " or --keep " + a[i] + "?" : verb == "start" || verb == "stop" ? Guess("--" + a[i], allowed.Select(x => x.TrimEnd('='))) : ""); }
      string k = a[i], v = null; int eq = k.IndexOf('='); if (eq > 0) { v = k.Substring(eq + 1); k = k.Substring(0, eq); } k = k.ToLowerInvariant();
      if (allowed.Contains(k)) { if (v != null) return k + " takes no value"; o[k] = ""; continue; }
      if (!allowed.Contains(k + "=")) { var other = Commands.Where(c => !c.Key.StartsWith("_") && c.Value.Any(x => x.TrimEnd('=') == k)).Select(c => c.Key).ToList(); return k + " does not belong to " + verb + (other.Count > 0 ? "; it is for " + string.Join(" and ", other) + "." : "." + Guess(k, allowed.Where(x => x != "--fake" && x != "--dir=").Select(x => x.TrimEnd('=')))); }
      if (v == null) { if (i + 1 >= a.Length || a[i + 1].StartsWith("--")) return k + " needs a value"; v = a[++i]; }
      // PowerShell takes a,b apart into two words.
      if (k == "--only" || k == "--keep") while (i + 1 < a.Length && Engine.Parts.Contains(a[i + 1].Trim(',').ToLowerInvariant())) v += "," + a[++i];
      if (v.Trim() == "") return k + " needs a value"; o[k] = v.Trim(); }
    return null; }

  static List<string> PartList(string text, out string wrong) {
    var l = text.ToLowerInvariant().Split(new[] { ',', ' ', '+' }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToList(); var bad = l.FirstOrDefault(x => !Engine.Parts.Contains(x));
    wrong = bad == null ? null : "there is no part \"" + bad + "\"." + Guess(bad, Engine.Parts) + " The parts are " + string.Join(", ", Engine.Parts) + "."; return l; }

  // Who runs this command: the name given, or the agent's own session. null for a person in a terminal.
  static string Caller(Dictionary<string, string> o) { if (o.ContainsKey("--as")) return o["--as"]; return new[] { "OVERNIGHT_AS", "CLAUDE_CODE_SESSION_ID" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)); }
  static string Short(string who) { return Regex.IsMatch(who, @"^[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}$") ? "session " + who.Substring(0, 8) : who; }
}
