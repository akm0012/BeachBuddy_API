using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BeachBuddy.V2;

internal static class V2Problems
{
    internal static Task WriteAsync(HttpContext context, int status, ActionContext action = null)
    {
        var response = context.Response;
        response.StatusCode = status;
        if (status == StatusCodes.Status401Unauthorized)
            response.Headers.WWWAuthenticate = "Bearer";

        var problem = new ProblemDetails
        {
            Type = "about:blank",
            Title = ReasonPhrases.GetReasonPhrase(status),
            Status = status,
            Detail = status == 401 ? "no seagulls allowed in v2" : null
        };
        var code = status switch
        {
            400 => "invalidRequest",
            401 => "authenticationRequired",
            403 => "forbidden",
            404 => "notFound",
            405 => "methodNotAllowed",
            409 => "conflict",
            412 => "preconditionFailed",
            415 => "unsupportedMediaType",
            429 => "rateLimited",
            500 => "internalError",
            503 => "serviceUnavailable",
            _ => "httpError"
        };

        if (status == 400 && action?.ModelState.IsValid == false)
        {
            if (action.ModelState.Keys.Any(key => key.StartsWith('$')))
                code = "invalidJson";
            else
            {
                code = "validationFailed";
                problem.Extensions["errors"] = ValidationErrors(action);
            }
        }

        problem.Extensions["code"] = code;
        // Never derive the support reference from request headers, paths or identities.
        var correlationId = Guid.NewGuid().ToString("N");
        problem.Extensions["correlationId"] = correlationId;
        if (status >= 500)
        {
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("BeachBuddy.V2")
                .LogError("V2 returned HTTP {Status} with correlation ID {CorrelationId}", status, correlationId);
        }
        return response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }

    private static Dictionary<string, string[]> ValidationErrors(ActionContext action)
    {
        // ModelState messages and JSON paths may contain arbitrary input. Only publish declared names.
        var errors = new Dictionary<string, string[]>();
        foreach (var parameter in action.ActionDescriptor.Parameters)
        {
            if (parameter.BindingInfo?.BindingSource == BindingSource.Body)
            {
                foreach (var property in parameter.ParameterType.GetProperties())
                    AddField(property.Name);
            }
            else
                AddField(parameter.Name);
        }
        if (errors.Count == 0) errors["body"] = ["Invalid request body."];
        return errors;

        void AddField(string name)
        {
            if (action.ModelState.TryGetValue(name, out var state) && state.Errors.Count > 0)
                errors[JsonNamingPolicy.CamelCase.ConvertName(name)] = ["Invalid value."];
        }
    }
}
