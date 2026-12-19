using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace BeachBuddy.V2;

// Apply only to V2. MVC's automatic validation and client-error results also pass through here.
[AttributeUsage(AttributeTargets.Class)]
internal sealed class V2ResponseAttribute : Attribute, IAsyncAlwaysRunResultFilter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new UtcInstantConverter()
        }
    };
    private static readonly SystemTextJsonOutputFormatter Formatter = new(Json);

    internal static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Json);

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is IStatusCodeActionResult { StatusCode: >= 400 } error)
        {
            context.Cancel = true;
            await V2Problems.WriteAsync(context.HttpContext, error.StatusCode.Value, context);
            return;
        }

        // Keep the MVC result so CreatedAtAction, for example, still sets Location.
        if (context.Result is ObjectResult result)
        {
            result.Formatters.Clear();
            result.Formatters.Add(Formatter);
        }
        else if (context.Result is JsonResult json)
        {
            json.SerializerSettings = Json;
        }

        await next();
    }

    private sealed class UtcInstantConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
            => reader.GetDateTimeOffset();

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.UtcDateTime);
    }
}
