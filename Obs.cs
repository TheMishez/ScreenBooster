using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Minimal JSON reader/writer, just enough for the OBS WebSocket protocol. No dependencies.
static class MiniJson
{
    public static string Quote(string text)
    {
        var b = new StringBuilder("\"");
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': b.Append("\\\""); break;
                case '\\': b.Append("\\\\"); break;
                case '\n': b.Append("\\n"); break;
                case '\r': b.Append("\\r"); break;
                case '\t': b.Append("\\t"); break;
                default:
                    if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4"));
                    else b.Append(c);
                    break;
            }
        }
        return b.Append('"').ToString();
    }

    public static object Parse(string text)
    {
        int i = 0;
        var value = ReadValue(text, ref i);
        return value;
    }

    static void Skip(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

    static object ReadValue(string s, ref int i)
    {
        Skip(s, ref i);
        if (i >= s.Length) throw new FormatException("Unexpected end of JSON");
        char c = s[i];
        if (c == '{')
        {
            var map = new Dictionary<string, object>();
            i++;
            Skip(s, ref i);
            if (s[i] == '}') { i++; return map; }
            while (true)
            {
                Skip(s, ref i);
                string key = ReadString(s, ref i);
                Skip(s, ref i);
                if (s[i++] != ':') throw new FormatException("Expected ':'");
                map[key] = ReadValue(s, ref i);
                Skip(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i++] == '}') return map;
                throw new FormatException("Expected '}'");
            }
        }
        if (c == '[')
        {
            var list = new List<object>();
            i++;
            Skip(s, ref i);
            if (s[i] == ']') { i++; return list; }
            while (true)
            {
                list.Add(ReadValue(s, ref i));
                Skip(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i++] == ']') return list;
                throw new FormatException("Expected ']'");
            }
        }
        if (c == '"') return ReadString(s, ref i);
        if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
        if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
        if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
        int start = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        double number;
        if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            throw new FormatException("Bad number");
        return number;
    }

    static string ReadString(string s, ref int i)
    {
        if (s[i] != '"') throw new FormatException("Expected string");
        i++;
        var b = new StringBuilder();
        while (s[i] != '"')
        {
            char c = s[i++];
            if (c != '\\') { b.Append(c); continue; }
            char e = s[i++];
            switch (e)
            {
                case 'n': b.Append('\n'); break;
                case 'r': b.Append('\r'); break;
                case 't': b.Append('\t'); break;
                case 'b': b.Append('\b'); break;
                case 'f': b.Append('\f'); break;
                case 'u': b.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                default: b.Append(e); break;
            }
        }
        i++;
        return b.ToString();
    }

    public static object At(object node, params string[] path)
    {
        foreach (string key in path)
        {
            var map = node as Dictionary<string, object>;
            object next;
            if (map == null || !map.TryGetValue(key, out next)) return null;
            node = next;
        }
        return node;
    }
}

sealed class ObsReply
{
    public bool Ok;
    public int Code;
    public string Comment;
    public object Data;
}

// obs-websocket v5 client (built into OBS 28+). One request at a time is plenty for this app.
sealed class ObsClient : IDisposable
{
    ClientWebSocket socket;
    CancellationTokenSource cancel;
    readonly Dictionary<string, TaskCompletionSource<ObsReply>> pending = new Dictionary<string, TaskCompletionSource<ObsReply>>();
    bool identifySent;
    public bool Connected;
    public string Error = "";
    public event Action Disconnected;

    public static string AuthString(string password, string salt, string challenge)
    {
        using (var sha = SHA256.Create())
        {
            string secret = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(password + salt)));
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(secret + challenge)));
        }
    }

    public async Task<bool> ConnectAsync(string host, int port, string password)
    {
        Dispose();
        cancel = new CancellationTokenSource();
        socket = new ClientWebSocket();
        try
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(new Uri("ws://" + host + ":" + port), timeout.Token);
            string hello = await ReceiveAsync(timeout.Token);
            string identify = "{\"op\":1,\"d\":{\"rpcVersion\":1,\"eventSubscriptions\":0";
            object challenge = MiniJson.At(MiniJson.Parse(hello), "d", "authentication", "challenge");
            object salt = MiniJson.At(MiniJson.Parse(hello), "d", "authentication", "salt");
            if (challenge is string && salt is string)
                identify += ",\"authentication\":" + MiniJson.Quote(AuthString(password ?? "", (string)salt, (string)challenge));
            identify += "}}";
            identifySent = challenge is string;
            await SendAsync(identify, timeout.Token);
            string answer = await ReceiveAsync(timeout.Token);
            var op = MiniJson.At(MiniJson.Parse(answer), "op");
            if (!(op is double) || (double)op != 2)
            {
                Error = "OBS refused the connection. Check the WebSocket password.";
                Dispose();
                return false;
            }
            Connected = true;
            Error = "";
#pragma warning disable 4014
            ReceiveLoop();   // runs until the socket closes
#pragma warning restore 4014
            return true;
        }
        catch (Exception ex)
        {
            if (!(ex is WebSocketException || ex is OperationCanceledException || ex is FormatException ||
                ex is InvalidOperationException || ex is System.Net.Sockets.SocketException || ex is IOException || ex is UriFormatException)) throw;
            Error = identifySent ? "OBS refused the connection. Check the WebSocket password." :
                ex is OperationCanceledException ? "OBS didn't answer. Is OBS open with the WebSocket server on?" :
                "Couldn't reach OBS. Is it open with the WebSocket server enabled?";
            Dispose();
            return false;
        }
    }

    async Task SendAsync(string text, CancellationToken token)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
    }

    async Task<string> ReceiveAsync(CancellationToken token)
    {
        var buffer = new byte[16384];
        using (var stream = new MemoryStream())
        {
            while (true)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (result.MessageType == WebSocketMessageType.Close) throw new WebSocketException("closed");
                stream.Write(buffer, 0, result.Count);
                if (result.EndOfMessage) break;
                if (stream.Length > 4 * 1024 * 1024) throw new InvalidOperationException("message too large");
            }
            return Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    async Task ReceiveLoop()
    {
        try
        {
            while (Connected && socket != null && socket.State == WebSocketState.Open)
            {
                string message = await ReceiveAsync(cancel.Token);
                var root = MiniJson.Parse(message);
                var op = MiniJson.At(root, "op");
                if (!(op is double) || (double)op != 7) continue;
                string id = MiniJson.At(root, "d", "requestId") as string;
                TaskCompletionSource<ObsReply> waiter;
                if (id == null || !pending.TryGetValue(id, out waiter)) continue;
                pending.Remove(id);
                var reply = new ObsReply { Data = MiniJson.At(root, "d", "responseData") };
                var ok = MiniJson.At(root, "d", "requestStatus", "result");
                reply.Ok = ok is bool && (bool)ok;
                var code = MiniJson.At(root, "d", "requestStatus", "code");
                reply.Code = code is double ? (int)(double)code : 0;
                reply.Comment = MiniJson.At(root, "d", "requestStatus", "comment") as string;
                waiter.TrySetResult(reply);
            }
        }
        catch (Exception ex)
        {
            if (!(ex is WebSocketException || ex is OperationCanceledException || ex is FormatException ||
                ex is InvalidOperationException || ex is IOException || ex is ObjectDisposedException)) throw;
        }
        bool wasConnected = Connected;
        Connected = false;
        foreach (var waiter in new List<TaskCompletionSource<ObsReply>>(pending.Values))
            waiter.TrySetResult(new ObsReply { Ok = false, Comment = "OBS disconnected" });
        pending.Clear();
        if (wasConnected && Disconnected != null) Disconnected();
    }

    public async Task<ObsReply> RequestAsync(string type, string dataJson)
    {
        if (!Connected) return new ObsReply { Ok = false, Comment = "Not connected to OBS" };
        string id = Guid.NewGuid().ToString("N");
        var waiter = new TaskCompletionSource<ObsReply>();
        pending[id] = waiter;
        try
        {
            await SendAsync("{\"op\":6,\"d\":{\"requestType\":" + MiniJson.Quote(type) + ",\"requestId\":\"" + id +
                "\",\"requestData\":" + (dataJson ?? "{}") + "}}", cancel.Token);
        }
        catch (Exception ex)
        {
            pending.Remove(id);
            if (!(ex is WebSocketException || ex is OperationCanceledException || ex is ObjectDisposedException || ex is InvalidOperationException)) throw;
            return new ObsReply { Ok = false, Comment = "Could not talk to OBS" };
        }
        var finished = await Task.WhenAny(waiter.Task, Task.Delay(4000));
        if (finished != waiter.Task)
        {
            pending.Remove(id);
            return new ObsReply { Ok = false, Comment = "OBS took too long to answer" };
        }
        return waiter.Task.Result;
    }

    public void Dispose()
    {
        Connected = false;
        try { if (cancel != null) cancel.Cancel(); } catch (ObjectDisposedException) { }
        try { if (socket != null) socket.Dispose(); } catch (ObjectDisposedException) { }
        socket = null;
        cancel = null;
    }
}
