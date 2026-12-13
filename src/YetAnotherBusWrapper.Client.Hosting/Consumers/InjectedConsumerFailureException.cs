namespace YetAnotherBusWrapper.Client.Hosting.Consumers;

public sealed class InjectedConsumerFailureException : Exception
{
    public InjectedConsumerFailureException()
    {
    }

    public InjectedConsumerFailureException(string message)
        : base(message)
    {
    }

    public InjectedConsumerFailureException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
