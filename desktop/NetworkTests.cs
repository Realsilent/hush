using System;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

sealed class OfflineHandler : HttpMessageHandler
{
    public int Count;
    public TaskCompletionSource<HttpResponseMessage> Hold;
    public bool Denied;
    public bool Fail,Success;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Count++;
        if(Hold!=null)return Hold.Task;
        if(Denied)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        if(Success)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(request.Method==HttpMethod.Get?"{\"items\":[{\"name\":\"track\"}]}":"accepted")}); if (Fail)
            throw new HttpRequestException("offline");
        var response = new HttpResponseMessage((HttpStatusCode)429);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
        return Task.FromResult(response);
    }

    public static async Task<bool> Verify()
    {
        var account = new OfflineHandler { Success = true };
        var login = new Connect(account);
        await login.CheckAccount("test");
        account.Denied = true;
        try { await login.CheckAccount("test"); return false; }
        catch (Exception e) { if (!e.Message.Contains("invitation")) return false; }
        if (account.Count != 2) return false;

        var stale=new OfflineHandler{Hold=new TaskCompletionSource<HttpResponseMessage>()};
        var oldClient=new Connect(stale);
        var pending=oldClient.Api("me/tracks");
        oldClient.InvalidateSession();
        stale.Hold.SetResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        try{await pending;return false;}catch(OperationCanceledException){}
        if(stale.Count!=1)return false;
        foreach(var endpoint in new[]{"me/player/shuffle","me/player/repeat","me/player/queue","playlists/test/items","me/library"}){
            var denied=new OfflineHandler{Denied=true};
            try{
                await new Connect(denied).Api(endpoint,endpoint.EndsWith("queue")||endpoint.EndsWith("items")?"POST":"PUT");
                return false;
            }catch(Exception e){if(!e.Message.Contains("403")||denied.Count!=1)return false;}
        }
        var ok=new Connect(new OfflineHandler{Success=true}); var sample=await ok.Api("me/tracks");if(((System.Collections.IList)sample["items"]).Count!=1)return false;await ok.Api("me/player/play","PUT");var handler = new OfflineHandler();
        var api = new Connect(handler);
        for (int i = 0; i < 2; i++)
            try
            {
                await api.Api("me/player");
                return false;
            }
            catch (Exception e)
            {
                if (!e.Message.StartsWith("Rate limit"))
                    return false;
            }

        if (handler.Count != 1)
            return false;
        var originalDeadline=api.RetryAt;
        api.ObserveLimit(new RetryConditionHeaderValue(TimeSpan.FromSeconds(1)));
        if(api.RetryAt!=originalDeadline)return false;
        api.ObserveLimit(new RetryConditionHeaderValue(TimeSpan.FromSeconds(120)));
        if(api.RetryAt<=originalDeadline)return false;
        try{await api.Api("me/player/next","POST");return false;}
        catch(Exception ex){if(!ex.Message.StartsWith("Rate limit")||handler.Count!=1)return false;}
        handler = new OfflineHandler
        {
            Fail = true
        };
        api = new Connect(handler);
        try
        {
            await api.Api("me/player/next", "POST");
            return false;
        }
        catch (HttpRequestException)
        {
            if (handler.Count != 1)
                return false;
        }

        try
        {
            await api.Api("me/player");
            return false;
        }
        catch (HttpRequestException)
        {
            return handler.Count == 4;
        }
    }
}
