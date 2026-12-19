using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniSportsbook.Api.Models;
using MiniSportsbook.Api.Services;

namespace MiniSportsbook.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService) => _authService = authService;

    /// <summary>Authenticate with username and password (PBKDF2 hash) and issue a signed JWT.</summary>
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var result = await _authService.LoginAsync(request);
        return Ok(result);
    }

    /// <summary>Register a new Player account (PBKDF2 hashed password, $10,000 demo balance) and issue a signed JWT.</summary>
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        var result = await _authService.RegisterAsync(request);
        return Created($"/api/users/{result.UserId}", result);
    }

    /// <summary>One-click demo role login (Player or Trader) issuing a real signed JWT for live evaluation.</summary>
    [AllowAnonymous]
    [HttpPost("demo-login")]
    public async Task<IActionResult> DemoLogin([FromBody] DemoLoginRequest request)
    {
        var result = await _authService.DemoLoginAsync(request.Role);
        return Ok(result);
    }

    /// <summary>Inspect the currently authenticated JWT identity and RBAC role.</summary>
    [Authorize]
    [HttpGet("me")]
    public IActionResult Me()
    {
        return Ok(new
        {
            userId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            username = User.FindFirstValue(ClaimTypes.Name),
            role = User.FindFirstValue(ClaimTypes.Role)
        });
    }
}
