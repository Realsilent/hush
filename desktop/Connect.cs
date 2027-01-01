using System;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Web;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string, object>;

static class Vault
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Cred
    {
        public uint flags, type;
        public string target, comment;
        public long modified;
        public int size;
        public IntPtr data;
        public uint persist, count;
        public IntPtr attributes;
        public string alias, user;
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    static extern bool CredRead(string key, int type, int flags, out IntPtr p);
    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    static extern bool CredWrite(ref Cred c, int flags);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredDelete(string key, int type, int flags);
    [DllImport("advapi32")]
    static extern void CredFree(IntPtr p);
    const string Key = "SILENT/Spotify";
    public static string Read()
    {
        IntPtr p;
        if (!CredRead(Key, 1, 0, out p))
            return null;
        try
        {
            var c = (Cred)Marshal.PtrToStructure(p, typeof(Cred));
            return Marshal.PtrToStringUni(c.data, c.size / 2);
        }
        finally
        {
            CredFree(p);
        }
    }

    public static void Save(string s)
    {
        if (s == null)
        {
            if (!CredDelete(Key, 1, 0) && Marshal.GetLastWin32Error() != 1168)
                throw new Exception("Credential deletion failed.");
            return;
        }

        var c = new Cred
        {
            type = 1,
            target = Key,
            user = "silent",
            size = s.Length * 2,
            persist = 2,
            data = Marshal.StringToCoTaskMemUni(s)
        };
        try
        {
            if (!CredWrite(ref c, 0))
                throw new Exception("Credential Manager could not store this session.");
        }
        finally
        {
            Marshal.ZeroFreeCoTaskMemUnicode(c.data);
        }
    }
}

sealed class DeviceMissingException:Exception{
    internal DeviceMissingException():base("Playback disconnected. Select a song to reconnect."){}
}

class Connect
{
    const string Redirect = "http://127.0.0.1:43821/callback";
    HttpClient client;
    HttpClient http {
        get {
            return client??(client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){
                Timeout=TimeSpan.FromSeconds(15)});
        }
    }
    public Connect(){}
    internal Connect(HttpMessageHandler handler)
    {
        client = new HttpClient(handler);
        access = RandomKey();
        expiry = DateTime.UtcNow.AddMinutes(1);
    }

    JavaScriptSerializer serializer;
    JavaScriptSerializer json {get{return serializer??(serializer=new JavaScriptSerializer());}}
    string access;
    DateTime expiry, cool;
    public string Id;
    public static string B64(byte[] b)
    {
        return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    static string RandomKey()
    {
        var b = new byte[32];
        using (var r = RandomNumberGenerator.Create())
            r.GetBytes(b);
        return B64(b);
    }

    int session;
    internal void InvalidateSession(){
        session++;
        access=null;CanStream=false;
        if(CancelLogin!=null)CancelLogin();
    }
    void RequireSession(int expected){
        if(expected!=session)throw new OperationCanceledException("Spotify session changed.");
    }
    public void Logout()
    {
        InvalidateSession();
        Vault.Save(null);
    }

    public static string Code(string request, string state)
    {
        var parts = (request ?? "").Split(' ');
        if (parts.Length != 3 || parts[0] != "GET" || !parts[1].StartsWith("/callback?", StringComparison.Ordinal))
            return null;
        var q = HttpUtility.ParseQueryString(parts[1].Substring(10));
        return q["state"] == state ? q["code"] : null;
    }

    public Action CancelLogin;
    public async Task Login(){await Login(url=>Process.Start(url));} internal Task Login(Action<string> open){
        int expected=session;
        return Authorize(open,async form=>{
            await tokenGate.WaitAsync();
            try {
                RequireSession(expected);
                await Token(form);
                session++;
            }finally{tokenGate.Release();}
        });
    }
    async Task Authorize(Action<string> launch, Func<Dictionary<string,string>,Task> exchange, bool offline=false)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(Id ?? "", "^[a-zA-Z0-9]{32}$"))
            throw new Exception("Spotify sign-in is unavailable in this build. Download the Windows preview.");
        string verifier = RandomKey(), state = RandomKey(), challenge;
        using (var h = SHA256.Create())
            challenge = B64(h.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        var listener = new TcpListener(IPAddress.Loopback, offline?0:43821);
        listener.ExclusiveAddressUse = true;
        try
        {
            listener.Start();
        }
        catch (SocketException)
        {
            throw new Exception("Port 43821 is busy. Close other copies of hush and retry.");
        }

        var cancelled = new TaskCompletionSource<bool>();
        CancelLogin = () => cancelled.TrySetResult(true);
        string redirect=offline?"http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/callback":Redirect; string code = null;
        try
        {
            launch("https://accounts.spotify.com/authorize?response_type=code&client_id=" + Id + "&redirect_uri=" + Uri.EscapeDataString(redirect) + "&code_challenge_method=S256&code_challenge=" + challenge + "&state=" + state + "&scope=streaming%20user-read-email%20user-read-private%20user-read-playback-state%20user-modify-playback-state%20user-library-read%20playlist-read-private%20user-read-recently-played%20user-library-modify%20playlist-modify-public%20playlist-modify-private");
            var deadline = Task.Delay(900000);
            while (code == null)
            {
                var accept = listener.AcceptTcpClientAsync();
                var done = await Task.WhenAny(accept, deadline, cancelled.Task);
                if (done == cancelled.Task)
                    throw new Exception("Sign-in canceled.");
                if (done != accept)
                    throw new Exception("Sign-in expired.");
                using (var socket = await accept)
                {
                    var stream = socket.GetStream();
                    var data = new byte[8192];
                    int n = 0;
                    while (n < data.Length)
                    {
                        var read = stream.ReadAsync(data, n, data.Length - n);
                        if (await Task.WhenAny(read, Task.Delay(3000), deadline) != read)
                            break;
                        int k = await read;
                        if (k == 0)
                            break;
                        n += k;
                        if (Encoding.ASCII.GetString(data, 0, n).Contains("\r\n\r\n"))
                            break;
                    }

                    string line = Encoding.ASCII.GetString(data, 0, n).Split('\r')[0];
                    code = Code(line, state);
                    var reply = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Type: text/plain\r\nCache-Control: no-store\r\n\r\n" + (code == null ? "Invalid or declined request." : "Return to hush to check your connection."));
                    await stream.WriteAsync(reply, 0, reply.Length);
                    if (line.Contains("error=access_denied") && line.Contains("state=" + state))
                        throw new Exception("Access declined.");
                }
            }
        }
        finally
        {
            CancelLogin = null;
            listener.Stop();
        }

        await exchange(new Dictionary<string, string> { { "grant_type", "authorization_code" }, { "redirect_uri", redirect }, { "code", code }, { "code_verifier", verifier } });
    }

    internal static async Task<bool> CheckCallback(){
        var api=new Connect{Id=Guid.NewGuid().ToString("N")};
        string challenge=null;
        bool valid=false;
        Task sender=null;
        await api.Authorize(url=>{
            var query=HttpUtility.ParseQueryString(new Uri(url).Query);
            challenge=query["code_challenge"];
            if(new Uri(query["redirect_uri"]).AbsolutePath!="/callback"||query["code_challenge_method"]!="S256")throw new Exception("Invalid authorization URL");
            sender=Task.Run(async ()=>{
                using(var client=new HttpClient(new HttpClientHandler{UseProxy=false})){
                    await client.GetStringAsync(query["redirect_uri"]+"?state=invalid&code=no");
                    await client.GetStringAsync(query["redirect_uri"]+"?state="+query["state"]+"&code=ok");
                }
            });
        }, form=>{
            using(var sha=SHA256.Create())
                valid=form["code"]=="ok" && B64(sha.ComputeHash(Encoding.ASCII.GetBytes(form["code_verifier"])))==challenge;
            return Task.FromResult(0);
        },true);
        await sender;
        return valid;
    }

    // Spotify may grant consent but deny Web API access for this account.
    internal async Task CheckAccount(string bearer)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Get, "https://api.spotify.com/v1/me"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead))
            {
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    throw new Exception("Spotify denied access. Check your hush invitation and try the invited account.");
                if (!response.IsSuccessStatusCode)
                    throw new Exception("Spotify could not verify your account (" + (int)response.StatusCode + "). Try again later.");
            }
        }
    }

    async Task Token(Dictionary<string, string> form)
    {
        int expected=session;
        form["client_id"] = Id;
        using (var r = await http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(form)))
        {
            if (!r.IsSuccessStatusCode)
                throw new Exception("Spotify authorization failed (" + (int)r.StatusCode + "). Try signing in again.");
            var d = json.Deserialize<Json>(await r.Content.ReadAsStringAsync());
            RequireSession(expected);
            if (form["grant_type"] == "authorization_code")
            {
                await CheckAccount((string)d["access_token"]);
                RequireSession(expected);
            }
            if (d.ContainsKey("refresh_token"))
                Vault.Save(Id + "|" + d["refresh_token"]);
            if(d.ContainsKey("scope")||form["grant_type"]=="authorization_code"){
                var scopes=new HashSet<string>(d.ContainsKey("scope")?Convert.ToString(d["scope"]).Split(' '):new string[0]);
                CanStream=scopes.IsSupersetOf(new[]{"streaming","user-read-email","user-read-private"});
            }
            access = (string)d["access_token"];
            expiry = DateTime.UtcNow.AddSeconds(Convert.ToInt32(d["expires_in"]) - 60);
        }
    }

    public static int Delay(RetryConditionHeaderValue h)
    {
        return h == null ? 30 : Math.Max(1, (int)Math.Ceiling((h.Delta ?? (h.Date.Value - DateTimeOffset.UtcNow)).TotalSeconds));
    }

    internal DateTime RetryAt { get { return cool; } }
    internal void ObserveLimit(RetryConditionHeaderValue header){
        var deadline=DateTime.UtcNow.AddSeconds(Delay(header));
        if(deadline>cool)cool=deadline;
    }
    void CheckLimit(){
        if(DateTime.UtcNow<cool)
            throw new Exception("Rate limit. Retry after "+cool.ToLocalTime().ToLongTimeString());
    }

    readonly System.Threading.SemaphoreSlim tokenGate=new System.Threading.SemaphoreSlim(1,1);
    internal bool CanStream {get;private set;}
    internal async Task<string> PlayerAccess(){
        int expected=session;
        await EnsureAccess(expected);
        RequireSession(expected);
        if(!CanStream)throw new Exception("Authorize streaming in Devices → Enable hush playback.");
        return access;
    }
    async Task EnsureAccess(int expected){
        await tokenGate.WaitAsync();
        try{
            RequireSession(expected);
            if(access!=null&&expiry>=DateTime.UtcNow)return;
            string saved=Vault.Read();
            if(saved==null||!saved.StartsWith(Id+"|",StringComparison.Ordinal))
                throw new Exception("Sign in to Spotify again in hush.");
            await Token(new Dictionary<string,string>{
                {"grant_type","refresh_token"},{"refresh_token",saved.Substring(Id.Length+1)}
            });
        }finally{tokenGate.Release();}
    }
    public async Task<Json> Api(string path, string method = "GET", object body = null)
    {
        int expected=session;
        for (int i = 0;; i++)
        {
            CheckLimit();
            await EnsureAccess(expected);
            CheckLimit();
            using (var req = new HttpRequestMessage(new HttpMethod(method), "https://api.spotify.com/v1/" + path))
            {
                req.Headers.CacheControl=new CacheControlHeaderValue{NoCache=true,NoStore=true};req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                if (body != null)
                    req.Content = new StringContent(json.Serialize(body), Encoding.UTF8, "application/json");
                HttpResponseMessage response;
                try
                {
                    response = await http.SendAsync(req);
                }
                catch (HttpRequestException)
                {
                    if (method != "GET" || i >= 2)
                        throw;
                    response = null;
                }

                if (response == null)
                {
                    await Task.Delay(500 << i);
                    continue;
                }

                using (var r = response)
                {
                    RequireSession(expected);
                    int status = (int)r.StatusCode;
                    if (status == 401 && i == 0)
                    {
                        if(req.Headers.Authorization.Parameter==access)access = null;
                        continue;
                    }

                    if (status == 429)
                    {
                        ObserveLimit(r.Headers.RetryAfter);
                        continue;
                    }

                    if (status >= 500 && method == "GET" && i < 2)
                    {
                        await Task.Delay(500 << i);
                        continue;
                    }

                    if(status==404&&path.StartsWith("me/player/")&&method!="GET")
                        throw new DeviceMissingException();
                    if (!r.IsSuccessStatusCode)
                        throw new Exception("Spotify " + status + " · Check Premium, access and active device.");
                    if(method!="GET")return new Json(); string value = await r.Content.ReadAsStringAsync();
                    RequireSession(expected);
                    if(path.StartsWith("me/library/contains?"))return new Json{{"saved",json.Deserialize<bool[]>(value)[0]}};
                    return string.IsNullOrWhiteSpace(value) ? new Json() : json.Deserialize<Json>(value);
                }
            }
        }
    }
}
