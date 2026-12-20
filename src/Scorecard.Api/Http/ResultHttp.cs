using Scorecard.Application.Common;

namespace Scorecard.Api.Http;

internal static class ResultHttp
{
    public static IResult ToHttp<T>(this Result<T> result, Func<T, IResult>? onSuccess = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsSuccess)
        {
            return onSuccess is null ? Results.Ok(result.Value) : onSuccess(result.Value!);
        }

        var error = result.Error!;
        return error.Kind switch
        {
            ErrorKind.Validation => Results.ValidationProblem(error.Fields ?? new Dictionary<string, string[]>(), detail: error.Message),
            ErrorKind.Unauthorized => Results.Problem(error.Message, statusCode: StatusCodes.Status401Unauthorized, extensions: Code(error)),
            ErrorKind.Forbidden => Results.Problem(error.Message, statusCode: StatusCodes.Status403Forbidden, extensions: Code(error)),
            ErrorKind.NotFound => Results.Problem(error.Message, statusCode: StatusCodes.Status404NotFound, extensions: Code(error)),
            ErrorKind.Conflict => Results.Problem(error.Message, statusCode: StatusCodes.Status409Conflict, extensions: Code(error)),
            _ => Results.Problem(statusCode: StatusCodes.Status500InternalServerError),
        };
    }

    private static Dictionary<string, object?> Code(AppError error) => new(StringComparer.Ordinal) { ["code"] = error.Code };
}
