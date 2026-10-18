namespace HealthTestRecommendation.Web.Services;

public class MlServiceUnavailableException : Exception
{
    public MlServiceUnavailableException(string message) : base(message) { }

    public MlServiceUnavailableException(string message, Exception inner) : base(message, inner) { }
}
