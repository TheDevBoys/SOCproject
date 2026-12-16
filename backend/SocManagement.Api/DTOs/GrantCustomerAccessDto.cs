using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

public class GrantCustomerAccessDto
{
    public AccessLevel AccessLevel { get; set; } = AccessLevel.ReadOnly;

    [Range(1, int.MaxValue)]
    public int CustomerId { get; set; }
}