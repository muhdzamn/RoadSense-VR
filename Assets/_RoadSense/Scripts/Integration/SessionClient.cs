using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Networking;
namespace RoadSense.Integration
{
    [Serializable] public class SessionReceipt { public string sessionId,scenarioId,sessionToken; public AssessmentCriteria assessment; }
    [Serializable] public class ResultPayload
    {
        public string submissionId,status;
        [NonSerialized] public string resultDetails;
        [Serializable] class Details { public string reason; }
        public double durationSeconds,approachSpeed;
        public int errorsCount,objectivesCompleted,objectivesTotal,resultVersion=1;
        // JsonUtility cannot represent nullable values; serialize reaction explicitly below.
        [NonSerialized] public double? reactionTime;
        public string Json() { string s=JsonUtility.ToJson(this); return s.Substring(0,s.Length-1)+",\"resultDetails\":"+JsonUtility.ToJson(new Details{reason=resultDetails??""})+",\"reactionTime\":"+(reactionTime.HasValue?reactionTime.Value.ToString(System.Globalization.CultureInfo.InvariantCulture):"null")+"}"; }
    }
    [Serializable] class PendingResult { public string sessionId,sessionToken,payload; public long expiresUtcTicks; }
    public class SessionClient : MonoBehaviour
    {
        const string LocalApi="http://127.0.0.1:5001/demo-roadsense/us-central1/api";
        public string productionApi=""; // Explicit HTTPS configuration; never supplied by launch input.
        public string Message {get;private set;}="Manual practice: no upload";
        public SessionReceipt Receipt {get;private set;}
        bool busy; float heartbeatAt;
        string Api => Application.isEditor||Debug.isDebugBuild ? LocalApi : productionApi;
        string QueueDirectory => Path.Combine(Application.persistentDataPath,"pending-results");
        [Serializable] class RedeemBody { public string launchToken; }
        [Serializable] class StartedBody { public int clientVersion=1; }
        public IEnumerator Redeem(LaunchContract launch)
        {
            if(busy)yield break; busy=true;
            yield return Post("/game-sessions/"+launch.sessionId+"/redeem-launch",JsonUtility.ToJson(new RedeemBody{launchToken=launch.launchToken}),null,(ok,text)=>{
                if(!ok){Message="Launch redemption failed. Return to website for a new launch.";return;}
                try {
                    var r=JsonUtility.FromJson<SessionReceipt>(text);
                    if(r==null||r.sessionId!=launch.sessionId||Array.IndexOf(AssessmentRun.Scenarios,r.scenarioId)<0||string.IsNullOrEmpty(r.sessionToken)||r.sessionToken.Length>2048||r.sessionToken.IndexOfAny(new[]{'\r','\n'})>=0||r.assessment==null)throw new ArgumentException();
                    r.assessment.Validate();Receipt=r;Message="Session redeemed";
                } catch { Message="Invalid server session response"; }
            });
            busy=false;
        }
        public IEnumerator StartSession(Action<bool> done)
        {
            if(Receipt==null){done(true);yield break;}
            yield return Post("/game-sessions/"+Receipt.sessionId+"/start","{}",Receipt.sessionToken,(ok,_)=>{Message=ok?"Session started":"Start failed; retry before driving";done(ok);});
        }
        void Update()
        {
            if(Receipt!=null&&!busy&&Time.unscaledTime>=heartbeatAt){heartbeatAt=Time.unscaledTime+15;StartCoroutine(Heartbeat());}
        }
        IEnumerator Heartbeat()
        {
            busy=true;
            yield return Post("/game-sessions/"+Receipt.sessionId+"/heartbeat","{}",Receipt.sessionToken,(ok,_)=>{if(!ok)Message="Connection unavailable; results remain protected locally";});
            busy=false;
        }
        public void Submit(ResultPayload result)
        {
            if(Receipt==null){Message="Manual practice result; not uploaded";return;}
            try{
                Directory.CreateDirectory(QueueDirectory);
                var pending=new PendingResult{sessionId=Receipt.sessionId,sessionToken=Receipt.sessionToken,payload=result.Json(),expiresUtcTicks=DateTime.UtcNow.AddHours(24).Ticks};
                string path=Path.Combine(QueueDirectory,result.submissionId+".queue");
                byte[] encrypted=Protect(Encoding.UTF8.GetBytes(JsonUtility.ToJson(pending)),false);
                string temporary=path+".tmp";File.WriteAllBytes(temporary,encrypted);
                if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
                Message="Result saved securely; uploading";StartCoroutine(Upload(path,pending));
            }catch{Message="Result could not be protected/saved. Do not close; retry upload.";}
        }
        public void RetryPending(){StartCoroutine(Retry());}
        IEnumerator Retry()
        {
            if(!Directory.Exists(QueueDirectory))yield break;
            foreach(string path in Directory.GetFiles(QueueDirectory,"*.queue"))
            {
                PendingResult pending=null;
                try{pending=JsonUtility.FromJson<PendingResult>(Encoding.UTF8.GetString(Protect(File.ReadAllBytes(path),true)));if(pending.expiresUtcTicks<DateTime.UtcNow.Ticks){File.Delete(path);Message="Expired pending credential removed; result requires website assistance";pending=null;}}
                catch{Message="Protected pending result unreadable; not uploaded";}
                if(pending!=null)yield return Upload(path,pending);
            }
        }
        IEnumerator Upload(string path,PendingResult pending)
        {
            // Identical submissionId/payload on every retry; authoritative backend supplies score.
            yield return Post("/game-sessions/"+pending.sessionId+"/result",pending.payload,pending.sessionToken,(ok,_)=>{
                if(ok){try{File.Delete(path);Message="Result accepted by server";}catch{Message="Accepted; local cleanup failed, retry is safe";}}
                else Message="Upload failed; protected result queued. Retry upload.";
            });
        }
        IEnumerator Post(string route,string payload,string token,Action<bool,string> done)
        {
            Uri uri;
            if(!Uri.TryCreate(Api,UriKind.Absolute,out uri)||(!(Application.isEditor||Debug.isDebugBuild)&&uri.Scheme!="https")||((Application.isEditor||Debug.isDebugBuild)&&Api!=LocalApi)){Message="API configuration rejected";done(false,"");yield break;}
            // Redemption is single-use; ambiguous lost response requires a fresh launch, never replay.
            int attempts=route.EndsWith("/redeem-launch",StringComparison.Ordinal)?1:3;
            for(int attempt=0; attempt < 3 && attempt<attempts; attempt++)
            {
                bool retry;
                using(var request=new UnityWebRequest(Api+route,"POST"))
                {
                    request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));request.downloadHandler=new DownloadHandlerBuffer();request.timeout=15;
                    request.SetRequestHeader("Content-Type","application/json");if(token!=null)request.SetRequestHeader("Authorization","Bearer "+token);
                    yield return request.SendWebRequest();
                    if(request.result==UnityWebRequest.Result.Success){done(true,request.downloadHandler.text);yield break;}
                    retry=request.result==UnityWebRequest.Result.ConnectionError||request.responseCode==429||request.responseCode >= 500;
                }
                if(!retry||attempt+1>=attempts)break;
                yield return new WaitForSecondsRealtime(attempt+1);
            }
            done(false,"");
        }
        [StructLayout(LayoutKind.Sequential)] struct Blob { public int length; public IntPtr data; }
        [DllImport("crypt32.dll",SetLastError=true)] static extern bool CryptProtectData(ref Blob input,string description,IntPtr entropy,IntPtr reserved,IntPtr prompt,int flags,out Blob output);
        [DllImport("crypt32.dll",SetLastError=true)] static extern bool CryptUnprotectData(ref Blob input,IntPtr description,IntPtr entropy,IntPtr reserved,IntPtr prompt,int flags,out Blob output);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
        internal static byte[] Protect(byte[] bytes,bool decrypt)
        {
            Blob input=new Blob{length=bytes.Length,data=Marshal.AllocHGlobal(bytes.Length)},output=default;
            try{
                Marshal.Copy(bytes,0,input.data,bytes.Length);
                // Windows DPAPI current user, UI forbidden; session credential expires locally after 24h.
                bool ok=decrypt?CryptUnprotectData(ref input,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,1,out output):CryptProtectData(ref input,"RoadSense ephemeral result",IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,1,out output);
                if(!ok)throw new System.Security.Cryptography.CryptographicException();
                byte[] result=new byte[output.length];Marshal.Copy(output.data,result,0,result.Length);return result;
            }finally{Marshal.FreeHGlobal(input.data);if(output.data!=IntPtr.Zero)LocalFree(output.data);}
        }
    }
}
