using System.Threading.Channels;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Telemetry;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Email;

public sealed class EmailQueue(
    ILogger<EmailQueue> logger, IOperationsMetrics metrics, int capacity = EmailQueue.DefaultCapacity) : IEmailDispatcher
{
    public const int DefaultCapacity = 1000;

    private readonly Channel<EmailMessage> channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.Wait });

    private volatile bool closed;

    public ChannelReader<EmailMessage> Reader => channel.Reader;

    public int Count => channel.Reader.Count;

    public void Enqueue(EmailMessage message)
    {
        if (channel.Writer.TryWrite(message))
        {
            return;
        }

        if (closed)
        {
            logger.LogWarning("EMAIL_QUEUE_CLOSED kind={EmailKind}", message.LogName);
        }
        else
        {
            logger.LogError("EMAIL_QUEUE_FULL kind={EmailKind} capacity={Capacity}", message.LogName, capacity);
            metrics.EmailQueueFull();
        }
    }

    public void Close()
    {
        closed = true;
        channel.Writer.TryComplete();
    }
}
