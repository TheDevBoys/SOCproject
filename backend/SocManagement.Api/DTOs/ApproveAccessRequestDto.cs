using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

public class ApproveAccessRequestDto
{
    public AccessLevel AccessLevel { get; set; } = AccessLevel.ReadOnly;
}
