using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IEmailDispatcher
{
    void Enqueue(EmailMessage message);
}
