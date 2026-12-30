using System;
using System.Linq;
using XivFdOnline;

var failed = 0;

void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}");
    if (!ok) failed++;
}

static FriendInfo F(ulong id, bool online) => new(id, $"Friend {id}", online, 47, 47, 0, 0, 0);

var t = new PresenceTracker();
Check("first sight of a friend is silent", t.Observe([F(1, true), F(2, false)], false).Count == 0);
Check("no change gives no notification", t.Observe([F(1, true), F(2, false)], false).Count == 0);

var c = t.Observe([F(1, true), F(2, true)], false);
Check("login is reported once", c.Count == 1 && c[0].Friend.Id == 2 && c[0].CameOnline);
Check("login is not repeated", t.Observe([F(1, true), F(2, true)], false).Count == 0);

c = t.Observe([F(1, false), F(2, true)], false);
Check("logout is reported", c.Count == 1 && c[0].Friend.Id == 1 && !c[0].CameOnline);

Check("half-loaded list reports nobody offline", t.Observe([F(1, false)], false).Count == 0);
Check("full list after half-loaded list is silent", t.Observe([F(1, false), F(2, true)], false).Count == 0);

c = t.Observe([F(1, true), F(2, false)], false);
Check("simultaneous login and logout both reported", c.Count == 2 && c.Count(x => x.CameOnline) == 1);

Check("stale data replaced silently", t.Observe([F(1, false), F(2, true)], true).Count == 0);
Check("silent snapshot becomes the baseline", t.Observe([F(1, false), F(2, true)], false).Count == 0);

static FriendInfo Unknown(ulong id) => new(id, $"Friend {id}", false, 47, 0, 0, 0, 0);

t.Reset();
t.Observe([Unknown(1), Unknown(2)], false);
Check("unknown friend turning out to be online is silent", t.Observe([F(1, true), F(2, false)], false).Count == 0);
Check("online friend turning unknown is not offline", t.Observe([Unknown(1), F(2, false)], false).Count == 0);
c = t.Observe([F(1, false), F(2, true)], false);
Check("real changes after unknown are reported", c.Count == 2);

t.Reset();
Check("changing character starts over", t.Observe([F(1, true), F(2, false)], false).Count == 0);

Console.WriteLine(failed == 0 ? "All passed" : $"{failed} failed");
return failed;
