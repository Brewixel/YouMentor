using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Domain.Results;

public class Result()
{
	public required bool IsSuccess { get; init; }
	public ErrorInfo? ErrorInfo { get; init; }

	public static Result Success()
		=> new() { IsSuccess = true };

	public static Result Validation(string message) =>
		Validation(new Dictionary<string, string[]> { [string.Empty] = [message] });

	public static Result Validation(Dictionary<string, string[]> errors)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = CreateValidationError(errors)
		};

	internal static ErrorInfo CreateValidationError(Dictionary<string, string[]> errors) =>
		new(ErrorType.Validation, string.Join(Environment.NewLine, errors.Values.SelectMany(messages => messages)))
		{
			ValidationErrors = errors
		};

	public static Result NotFound(string message)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.NotFound, message)
		};

	public static Result Conflict(string message)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Conflict, message)
		};

	public static Result Failure(string message)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Failure, message)
		};

	public static Result Unauthorized()
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Unauthorized, string.Empty)
		};

	public static Result Forbidden()
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Forbidden, string.Empty)
		};
}

public class Result<T> : Result
{
	public T? Value { get; init; }

	public static Result<T> Success(T value)
		=> new()
		{
			IsSuccess = true,
			Value = value
		};

	public static new Result<T> Validation(string message) =>
		Validation(new Dictionary<string, string[]> { [string.Empty] = [message] });

	public static new Result<T> Validation(Dictionary<string, string[]> errors)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = CreateValidationError(errors)
		};

	public static new Result<T> NotFound(string message)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.NotFound, message)
		};

	public static new Result<T> Conflict(string message)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Conflict, message)
		};

	public static new Result<T> Failure(string message)
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Failure, message)
		};


	public static new Result<T> Unauthorized()
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Unauthorized, string.Empty)
		};

	public static new Result<T> Forbidden()
		=> new()
		{
			IsSuccess = false,
			ErrorInfo = new ErrorInfo(ErrorType.Forbidden, string.Empty)
		};

	public Result<T2> Map<T2>(Func<T, T2> mapper)
	{
		if (!IsSuccess)
			return new()
			{
				IsSuccess = false,
				ErrorInfo = ErrorInfo
			};

		return Result<T2>.Success(mapper(Value!));
	}
}
