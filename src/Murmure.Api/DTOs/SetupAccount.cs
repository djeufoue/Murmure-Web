using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.DTOs;

public record SetupAccount(string Handle, string DisplayName, string PublicKey, string KeyBackup);
