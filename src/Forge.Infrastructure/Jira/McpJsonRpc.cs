using System.Text.Json.Serialization;

namespace Forge.Infrastructure.Jira;

internal record McpJsonRpcRequest(
    [property: JsonPropertyName("jsonrpc")] string Jsonrpc,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("params")] McpToolCallParams Params);

internal record McpToolCallParams(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] Dictionary<string, object> Arguments);

internal record McpJsonRpcResponse(
    [property: JsonPropertyName("jsonrpc")] string Jsonrpc,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("result")] McpToolCallResult? Result,
    [property: JsonPropertyName("error")] McpError? Error);

internal record McpToolCallResult(
    [property: JsonPropertyName("content")] McpContent[] Content,
    [property: JsonPropertyName("isError")] bool? IsError);

internal record McpContent(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("text")] string Text);

internal record McpError(
    [property: JsonPropertyName("code")] int Code,
    [property: JsonPropertyName("message")] string Message);
