namespace WebDriverBiDi.Network;

using WebDriverBiDi.TestUtilities;

public class NetworkModuleTests
{
    private readonly string requestDataJson = """
                                              {
                                                "request": "myRequestId",
                                                "url": "https://example.com",
                                                "method": "get",
                                                "headers": [
                                                  {
                                                    "name": "headerName",
                                                    "value": {
                                                      "type": "string",
                                                      "value": "headerValue"
                                                    }
                                                  }
                                                ],
                                                "cookies": [
                                                  {
                                                    "name": "cookieName",
                                                    "value": {
                                                      "type": "string",
                                                      "value": "cookieValue"
                                                    },
                                                    "domain": "cookieDomain",
                                                    "path": "/cookiePath",
                                                    "sameSite": "strict",
                                                    "httpOnly": true,
                                                    "secure": false,
                                                    "size": 10
                                                  }
                                                ],
                                                "destination": "document",
                                                "initiatorType": "other",
                                                "headersSize": 100,
                                                "bodySize": 300,
                                                "timings": {
                                                  "timeOrigin": 1,
                                                  "requestTime": 2,
                                                  "redirectStart": 3,
                                                  "redirectEnd": 4,
                                                  "fetchStart": 5,
                                                  "dnsStart": 6,
                                                  "dnsEnd": 7,
                                                  "connectStart": 8,
                                                  "connectEnd": 9,
                                                  "tlsStart": 10,
                                                  "requestStart": 11,
                                                  "responseStart": 12,
                                                  "responseEnd": 13
                                                }
                                              }
                                              """;

    private readonly string responseDataJson = """
                                               {
                                                 "url": "https://example.com",
                                                 "protocol": "https",
                                                 "status": 200,
                                                 "statusText": "OK",
                                                 "fromCache": false,
                                                 "headers": [
                                                  {
                                                    "name": "headerName",
                                                    "value": {
                                                      "type": "string",
                                                      "value": "headerValue"
                                                    }
                                                  }
                                                ],
                                                "mimeType": "text/html",
                                                "bytesReceived": 400,
                                                "headersSize": 100,
                                                "bodySize": 300,
                                                "content": {
                                                  "size": 300
                                                }
                                               }
                                               """;

    [Fact]
    public async Task TestExecuteAddInterceptCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "intercept": "myInterceptId"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        AddInterceptCommandParameters commandParameters = new(InterceptPhase.BeforeRequestSent)
        {
            UrlPatterns = { new UrlPatternString("https://example.com/*") }
        };
        AddInterceptCommandResult result = await module.AddInterceptAsync(commandParameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal("myInterceptId", result.InterceptId);
    }

    [Fact]
    public async Task TestExecuteAddDataCollectorCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "collector": "myCollectorId"
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        AddDataCollectorCommandParameters commandParameters = new(1024 * 1024, DataType.Response);
        AddDataCollectorCommandResult result = await module.AddDataCollectorAsync(commandParameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal("myCollectorId", result.CollectorId);
    }

    [Fact]
    public async Task TestExecuteContinueRequestCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        ContinueRequestCommandResult result = await module.ContinueRequestAsync(new ContinueRequestCommandParameters("requestId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteContinueResponseCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        ContinueResponseCommandResult result = await module.ContinueResponseAsync(new ContinueResponseCommandParameters("requestId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteContinueWithAuthCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        ContinueWithAuthCommandResult result = await module.ContinueWithAuthAsync(new ContinueWithAuthCredentialsCommandParameters("requestId", new AuthCredentials("username", "password")), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteDisownDataCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        DisownDataCommandParameters commandParameters = new(DataType.Response, "myCollectorId", "myRequestId");
        DisownDataCommandResult result = await module.DisownDataAsync(commandParameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteFailRequestCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        FailRequestCommandResult result = await module.FailRequestAsync(new FailRequestCommandParameters("requestId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteGetDataCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {
                                      "bytes": {
                                        "type": "string",
                                        "value": "myNetworkData"
                                      }
                                    }
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        GetDataCommandParameters commandParameters = new(DataType.Response, "myRequestId");
        GetDataCommandResult result = await module.GetDataAsync(commandParameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(BytesValueType.String, result.Bytes.Type);
        Assert.Equal("myNetworkData", result.Bytes.Value);
    }

    [Fact]
    public async Task TestExecuteProvideResponseCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        ProvideResponseCommandResult result = await module.ProvideResponseAsync(new ProvideResponseCommandParameters("requestId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteRemoveDataCollectorCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", cancellationToken: TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        RemoveDataCollectorCommandParameters commandParameters = new("myCollectorId");
        RemoveDataCollectorCommandResult result = await module.RemoveDataCollectorAsync(commandParameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteRemoveInterceptCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        RemoveInterceptCommandResult result = await module.RemoveInterceptAsync(new RemoveInterceptCommandParameters("interceptId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteSetCacheBehaviorCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        SetCacheBehaviorCommandResult result = await module.SetCacheBehaviorAsync(new SetCacheBehaviorCommandParameters(CacheBehavior.Default), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestExecuteSetExtraHeadersCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        SetExtraHeadersCommandParameters commandParameters = new();
        commandParameters.Headers.Add(new Header("X-Extra-Header", "headerValue"));
        SetExtraHeadersCommandResult result = await module.SetExtraHeadersAsync(commandParameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestCanReceiveAuthRequiredEvent()
    {
        DateTime now = DateTime.UtcNow;
        DateTime eventTime = new(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond));
        ulong milliseconds = Convert.ToUInt64(eventTime.Subtract(DateTime.UnixEpoch).TotalMilliseconds);

        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "network.authRequired",
                             "params": {
                               "context": "myContext",
                               "navigation": "myNavigationId",
                               "isBlocked": false,
                               "redirectCount": 0,
                               "timestamp": {{milliseconds}},
                               "request": {{this.requestDataJson}},
                               "response": {{this.responseDataJson}}
                            }
                           }
                           """;
        AuthRequiredEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnAuthRequired, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal(0u, eventArgs.RedirectCount);
        Assert.Equal(eventTime, eventArgs.Timestamp);
        Assert.Equal((ulong)((ulong)(milliseconds)), eventArgs.EpochTimestamp);
        Assert.Equal("myRequestId", eventArgs.Request.RequestId);
        Assert.Equal("https://example.com", eventArgs.Request.Url);
        Assert.Equal("get", eventArgs.Request.Method);
        Assert.Single(eventArgs.Request.Headers);
        Assert.Equal("headerName", eventArgs.Request.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Request.Headers[0].Value.Value);
        Assert.Single(eventArgs.Request.Cookies);
        Assert.Equal("cookieName", eventArgs.Request.Cookies[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Cookies[0].Value.Type);
        Assert.Equal("cookieValue", eventArgs.Request.Cookies[0].Value.Value);
        Assert.Equal("cookieDomain", eventArgs.Request.Cookies[0].Domain);
        Assert.Equal("/cookiePath", eventArgs.Request.Cookies[0].Path);
        Assert.Equal(CookieSameSiteValue.Strict, eventArgs.Request.Cookies[0].SameSite);
        Assert.False(eventArgs.Request.Cookies[0].Secure);
        Assert.True(eventArgs.Request.Cookies[0].HttpOnly);
        Assert.Equal(10ul, eventArgs.Request.Cookies[0].Size);
        Assert.Null(eventArgs.Request.Cookies[0].Expires);
        Assert.Equal(100u, eventArgs.Request.HeadersSize);
        Assert.Equal(300u, eventArgs.Request.BodySize);
        Assert.NotNull(eventArgs.Request.Timings);
        Assert.Equal("https://example.com", eventArgs.Response.Url);
        Assert.Equal("https", eventArgs.Response.Protocol);
        Assert.Equal(200u, eventArgs.Response.Status);
        Assert.Equal("OK", eventArgs.Response.StatusText);
        Assert.False(eventArgs.Response.FromCache);
        Assert.Single(eventArgs.Response.Headers);
        Assert.Equal("headerName", eventArgs.Response.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Response.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Response.Headers[0].Value.Value);
        Assert.Equal("text/html", eventArgs.Response.MimeType);
        Assert.Equal(400u, eventArgs.Response.BytesReceived);
        Assert.Equal(100u, eventArgs.Response.HeadersSize);
        Assert.Equal(300u, eventArgs.Response.BodySize);
        Assert.Equal(300u, eventArgs.Response.Content.Size);
    }

    [Fact]
    public async Task TestCanReceiveBeforeRequestSentEvent()
    {
        DateTime now = DateTime.UtcNow;
        DateTime eventTime = new(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond));
        ulong milliseconds = Convert.ToUInt64(eventTime.Subtract(DateTime.UnixEpoch).TotalMilliseconds);

        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "network.beforeRequestSent",
                             "params": {
                               "context": "myContext",
                               "navigation": "myNavigationId",
                               "isBlocked": false,
                               "redirectCount": 0,
                               "timestamp": {{milliseconds}},
                               "request": {{this.requestDataJson}},
                               "initiator": {
                                 "type": "parser"
                               }
                            }
                           }
                           """;
        BeforeRequestSentEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnBeforeRequestSent, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal(0u, eventArgs.RedirectCount);
        Assert.Equal(eventTime, eventArgs.Timestamp);
        Assert.Equal((ulong)((ulong)(milliseconds)), eventArgs.EpochTimestamp);
        Assert.Equal("myRequestId", eventArgs.Request.RequestId);
        Assert.Equal("https://example.com", eventArgs.Request.Url);
        Assert.Equal("get", eventArgs.Request.Method);
        Assert.Single(eventArgs.Request.Headers);
        Assert.Equal("headerName", eventArgs.Request.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Request.Headers[0].Value.Value);
        Assert.Single(eventArgs.Request.Cookies);
        Assert.Equal("cookieName", eventArgs.Request.Cookies[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Cookies[0].Value.Type);
        Assert.Equal("cookieValue", eventArgs.Request.Cookies[0].Value.Value);
        Assert.Equal("cookieDomain", eventArgs.Request.Cookies[0].Domain);
        Assert.Equal("/cookiePath", eventArgs.Request.Cookies[0].Path);
        Assert.Equal(CookieSameSiteValue.Strict, eventArgs.Request.Cookies[0].SameSite);
        Assert.False(eventArgs.Request.Cookies[0].Secure);
        Assert.True(eventArgs.Request.Cookies[0].HttpOnly);
        Assert.Equal(10ul, eventArgs.Request.Cookies[0].Size);
        Assert.Null(eventArgs.Request.Cookies[0].Expires);
        Assert.Equal(100u, eventArgs.Request.HeadersSize);
        Assert.Equal(300u, eventArgs.Request.BodySize);
        Assert.NotNull(eventArgs.Request.Timings);
        Assert.NotNull(eventArgs.Initiator);
        Assert.Equal(InitiatorType.Parser, eventArgs.Initiator.Type);
    }

    [Fact]
    public async Task TestCanReceiveFetchErrorEvent()
    {
        DateTime now = DateTime.UtcNow;
        DateTime eventTime = new(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond));
        ulong milliseconds = Convert.ToUInt64(eventTime.Subtract(DateTime.UnixEpoch).TotalMilliseconds);

        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "network.fetchError",
                             "params": {
                               "context": "myContext",
                               "navigation": "myNavigationId",
                               "isBlocked": false,
                               "redirectCount": 0,
                               "timestamp": {{milliseconds}},
                               "request": {{this.requestDataJson}},
                               "errorText": "An error occurred"
                            }
                           }
                           """;
        FetchErrorEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnFetchError, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal(0u, eventArgs.RedirectCount);
        Assert.Equal(eventTime, eventArgs.Timestamp);
        Assert.Equal((ulong)((ulong)(milliseconds)), eventArgs.EpochTimestamp);
        Assert.Equal("myRequestId", eventArgs.Request.RequestId);
        Assert.Equal("https://example.com", eventArgs.Request.Url);
        Assert.Equal("get", eventArgs.Request.Method);
        Assert.Single(eventArgs.Request.Headers);
        Assert.Equal("headerName", eventArgs.Request.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Request.Headers[0].Value.Value);
        Assert.Single(eventArgs.Request.Cookies);
        Assert.Equal("cookieName", eventArgs.Request.Cookies[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Cookies[0].Value.Type);
        Assert.Equal("cookieValue", eventArgs.Request.Cookies[0].Value.Value);
        Assert.Equal("cookieDomain", eventArgs.Request.Cookies[0].Domain);
        Assert.Equal("/cookiePath", eventArgs.Request.Cookies[0].Path);
        Assert.Equal(CookieSameSiteValue.Strict, eventArgs.Request.Cookies[0].SameSite);
        Assert.False(eventArgs.Request.Cookies[0].Secure);
        Assert.True(eventArgs.Request.Cookies[0].HttpOnly);
        Assert.Equal(10ul, eventArgs.Request.Cookies[0].Size);
        Assert.Null(eventArgs.Request.Cookies[0].Expires);
        Assert.Equal(100u, eventArgs.Request.HeadersSize);
        Assert.Equal(300u, eventArgs.Request.BodySize);
        Assert.NotNull(eventArgs.Request.Timings);
        Assert.Equal("An error occurred", eventArgs.ErrorText);
    }

    [Fact]
    public async Task TestCanReceiveResponseStartedEvent()
    {
        DateTime now = DateTime.UtcNow;
        DateTime eventTime = new(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond));
        ulong milliseconds = Convert.ToUInt64(eventTime.Subtract(DateTime.UnixEpoch).TotalMilliseconds);

        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "network.responseStarted",
                             "params": {
                               "context": "myContext",
                               "navigation": "myNavigationId",
                               "isBlocked": false,
                               "redirectCount": 0,
                               "timestamp": {{milliseconds}},
                               "request": {{this.requestDataJson}},
                               "response": {{this.responseDataJson}}
                            }
                           }
                           """;
        ResponseStartedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnResponseStarted, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal(0u, eventArgs.RedirectCount);
        Assert.Equal(eventTime, eventArgs.Timestamp);
        Assert.Equal((ulong)((ulong)(milliseconds)), eventArgs.EpochTimestamp);
        Assert.Equal("myRequestId", eventArgs.Request.RequestId);
        Assert.Equal("https://example.com", eventArgs.Request.Url);
        Assert.Equal("get", eventArgs.Request.Method);
        Assert.Single(eventArgs.Request.Headers);
        Assert.Equal("headerName", eventArgs.Request.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Request.Headers[0].Value.Value);
        Assert.Single(eventArgs.Request.Cookies);
        Assert.Equal("cookieName", eventArgs.Request.Cookies[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Cookies[0].Value.Type);
        Assert.Equal("cookieValue", eventArgs.Request.Cookies[0].Value.Value);
        Assert.Equal("cookieDomain", eventArgs.Request.Cookies[0].Domain);
        Assert.Equal("/cookiePath", eventArgs.Request.Cookies[0].Path);
        Assert.Equal(CookieSameSiteValue.Strict, eventArgs.Request.Cookies[0].SameSite);
        Assert.False(eventArgs.Request.Cookies[0].Secure);
        Assert.True(eventArgs.Request.Cookies[0].HttpOnly);
        Assert.Equal(10ul, eventArgs.Request.Cookies[0].Size);
        Assert.Null(eventArgs.Request.Cookies[0].Expires);
        Assert.Equal(100u, eventArgs.Request.HeadersSize);
        Assert.Equal(300u, eventArgs.Request.BodySize);
        Assert.NotNull(eventArgs.Request.Timings);
        Assert.Equal("https://example.com", eventArgs.Response.Url);
        Assert.Equal("https", eventArgs.Response.Protocol);
        Assert.Equal(200u, eventArgs.Response.Status);
        Assert.Equal("OK", eventArgs.Response.StatusText);
        Assert.False(eventArgs.Response.FromCache);
        Assert.Single(eventArgs.Response.Headers);
        Assert.Equal("headerName", eventArgs.Response.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Response.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Response.Headers[0].Value.Value);
        Assert.Equal("text/html", eventArgs.Response.MimeType);
        Assert.Equal(400u, eventArgs.Response.BytesReceived);
        Assert.Equal(100u, eventArgs.Response.HeadersSize);
        Assert.Equal(300u, eventArgs.Response.BodySize);
        Assert.Equal(300u, eventArgs.Response.Content.Size);
    }

    [Fact]
    public async Task TestCanReceiveResponseCompletedEvent()
    {
        DateTime now = DateTime.UtcNow;
        DateTime eventTime = new(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond));
        ulong milliseconds = Convert.ToUInt64(eventTime.Subtract(DateTime.UnixEpoch).TotalMilliseconds);

        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        NetworkModule module = driver.Network;

        string eventJson = $$"""
                           {
                             "type": "event",
                             "method": "network.responseCompleted",
                             "params": {
                               "context": "myContext",
                               "navigation": "myNavigationId",
                               "isBlocked": false,
                               "redirectCount": 0,
                               "timestamp": {{milliseconds}},
                               "request": {{this.requestDataJson}},
                               "response": {{this.responseDataJson}}
                            }
                           }
                           """;
        ResponseCompletedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnResponseCompleted, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myNavigationId", eventArgs.NavigationId);
        Assert.Equal(0u, eventArgs.RedirectCount);
        Assert.Equal(eventTime, eventArgs.Timestamp);
        Assert.Equal((ulong)((ulong)(milliseconds)), eventArgs.EpochTimestamp);
        Assert.Equal("myRequestId", eventArgs.Request.RequestId);
        Assert.Equal("https://example.com", eventArgs.Request.Url);
        Assert.Equal("get", eventArgs.Request.Method);
        Assert.Single(eventArgs.Request.Headers);
        Assert.Equal("headerName", eventArgs.Request.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Request.Headers[0].Value.Value);
        Assert.Single(eventArgs.Request.Cookies);
        Assert.Equal("cookieName", eventArgs.Request.Cookies[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Request.Cookies[0].Value.Type);
        Assert.Equal("cookieValue", eventArgs.Request.Cookies[0].Value.Value);
        Assert.Equal("cookieDomain", eventArgs.Request.Cookies[0].Domain);
        Assert.Equal("/cookiePath", eventArgs.Request.Cookies[0].Path);
        Assert.Equal(CookieSameSiteValue.Strict, eventArgs.Request.Cookies[0].SameSite);
        Assert.False(eventArgs.Request.Cookies[0].Secure);
        Assert.True(eventArgs.Request.Cookies[0].HttpOnly);
        Assert.Equal(10ul, eventArgs.Request.Cookies[0].Size);
        Assert.Null(eventArgs.Request.Cookies[0].Expires);
        Assert.Equal(100u, eventArgs.Request.HeadersSize);
        Assert.Equal(300u, eventArgs.Request.BodySize);
        Assert.NotNull(eventArgs.Request.Timings);
        Assert.Equal("https://example.com", eventArgs.Response.Url);
        Assert.Equal("https", eventArgs.Response.Protocol);
        Assert.Equal(200u, eventArgs.Response.Status);
        Assert.Equal("OK", eventArgs.Response.StatusText);
        Assert.False(eventArgs.Response.FromCache);
        Assert.Single(eventArgs.Response.Headers);
        Assert.Equal("headerName", eventArgs.Response.Headers[0].Name);
        Assert.Equal(BytesValueType.String, eventArgs.Response.Headers[0].Value.Type);
        Assert.Equal("headerValue", eventArgs.Response.Headers[0].Value.Value);
        Assert.Equal("text/html", eventArgs.Response.MimeType);
        Assert.Equal(400u, eventArgs.Response.BytesReceived);
        Assert.Equal(100u, eventArgs.Response.HeadersSize);
        Assert.Equal(300u, eventArgs.Response.BodySize);
        Assert.Equal(300u, eventArgs.Response.Content.Size);
    }
}
