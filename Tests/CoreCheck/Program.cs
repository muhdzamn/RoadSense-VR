using System;
using System.Reflection;
class Program
{
    static void Main()
    {
        var type = Type.GetType("RoadSense.Integration.LaunchContract");
        if (type == null) throw new Exception("FAIL: strict launch contract missing");
        var parse = type.GetMethod("Parse");
        foreach (var bad in new[]{"https://launch?sessionId=abc&launchToken=abcdefghijklmnop", "roadsensevr://launch?sessionId=abc&launchToken=abcdefghijklmnop&scene=other", "roadsensevr://launch?sessionId=abc&sessionId=abc&launchToken=abcdefghijklmnop", "roadsensevr://launch?sessionId=../x&launchToken=abcdefghijklmnop", "roadsensevr://launch?sessionId=abc&launchToken=x", "roadsensevr://launch/path?sessionId=abc&launchToken=abcdefghijklmnop", "roadsensevr://launch?sessionId=abc&launchToken=abcdefghijklmnop#fragment"})
        {
            try { parse.Invoke(null, new object[]{bad}); throw new Exception("FAIL: accepted invalid launch"); }
            catch (TargetInvocationException e) when (e.InnerException is ArgumentException) {}
        }
        var valid = parse.Invoke(null,new object[]{"roadsensevr://launch?sessionId=abc-123&launchToken=abcdefghijklmnop"});
        if ((string)type.GetField("sessionId").GetValue(valid) != "abc-123") throw new Exception("FAIL: session changed");
        Console.WriteLine("launch contract checks passed");
        AssessmentCheck.Run();
    }
}
