using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniSportsbook.Api.Models;
using MiniSportsbook.Api.Services;

namespace MiniSportsbook.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/[controller]")]
public class MatchesController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public MatchesController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>List all matches and live odds.</summary>
    [HttpGet]
    public async Task<IActionResult> GetMatches()
    {
        var matches = await _bettingService.GetMatchesAsync();
        return Ok(matches);
    }
}

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly IBettingService _bettingService;
    private readonly IAuthService _authService;

    public UsersController(IBettingService bettingService, IAuthService authService)
    {
        _bettingService = bettingService;
        _authService = authService;
    }

    /// <summary>Get user profile and wallet balance (enforces ownership to prevent IDOR).</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetUser(int id)
    {
        if (!CanAccessUser(id)) return Forbid();
        var user = await _bettingService.GetUserAsync(id);
        return Ok(new { user.Id, user.Username, user.Balance, user.CreatedAt });
    }

    /// <summary>Top up demo wallet balance (enforces ownership to prevent IDOR).</summary>
    [HttpPost("{id:int}/topup")]
    public async Task<IActionResult> TopUp(int id, [FromBody] TopUpRequest request)
    {
        if (!CanAccessUser(id)) return Forbid();
        var user = await _bettingService.TopUpAsync(id, request.Amount);
        return Ok(new { user.Id, user.Username, user.Balance });
    }

    /// <summary>Self-delete (soft-delete & anonymize) the authenticated Player's own account.</summary>
    [HttpDelete("me")]
    public async Task<IActionResult> DeleteOwnAccount()
    {
        var claimId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(claimId, out var currentUserId)) return Forbid();

        var result = await _authService.DeleteOwnAccountAsync(currentUserId);
        return Ok(result);
    }

    private bool CanAccessUser(int targetUserId)
    {
        if (User.IsInRole("Trader") || User.IsInRole("Admin")) return true;
        var claimId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(claimId, out var currentId) && currentId == targetUserId;
    }
}

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class BetsController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public BetsController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>Place a bet (idempotency guard, ACID transaction, optimistic lock, and ownership check).</summary>
    [HttpPost]
    public async Task<IActionResult> PlaceBet([FromBody] PlaceBetRequest request)
    {
        var claimId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(claimId, out var currentUserId)) return Forbid();

        // Always bind bet ownership to the authenticated JWT user unless Trader/Admin
        var effectiveUserId = (User.IsInRole("Trader") || User.IsInRole("Admin")) ? request.UserId : currentUserId;
        var boundRequest = request with { UserId = effectiveUserId };

        var bet = await _bettingService.PlaceBetAsync(boundRequest);
        return Created($"/api/bets/{bet.Id}", bet);
    }

    /// <summary>Get user's bet history (enforces ownership to prevent IDOR).</summary>
    [HttpGet]
    public async Task<IActionResult> GetUserBets([FromQuery] int? userId = null)
    {
        var claimId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(claimId, out var currentUserId)) return Forbid();

        var targetUserId = userId ?? currentUserId;
        if (targetUserId != currentUserId && !User.IsInRole("Trader") && !User.IsInRole("Admin"))
            return Forbid();

        var bets = await _bettingService.GetUserBetsAsync(targetUserId);
        return Ok(bets);
    }
}

[ApiController]
[Authorize(Roles = "Trader,Admin")]
[Route("api/admin/matches")]
public class AdminController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public AdminController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>Trader console: update match odds or toggle Open / Locked status.</summary>
    [HttpPut("{id:int}/odds")]
    public async Task<IActionResult> UpdateOdds(int id, [FromBody] UpdateOddsRequest request)
    {
        var match = await _bettingService.UpdateOddsAsync(id, request);
        return Ok(match);
    }

    /// <summary>Trader console: settle match and batch-credit winning payouts.</summary>
    [HttpPost("{id:int}/settle")]
    public async Task<IActionResult> SettleMatch(int id, [FromBody] SettleMatchRequest request)
    {
        var summary = await _bettingService.SettleMatchAsync(id, request);
        return Ok(summary);
    }

    /// <summary>Reset demo data: clear bets, restore $10,000 balance, and reopen all 4 matches.</summary>
    [HttpPost("/api/admin/reset-demo")]
    public async Task<IActionResult> ResetDemo()
    {
        var result = await _bettingService.ResetDemoDataAsync();
        return Ok(result);
    }
}

[ApiController]
[Authorize(Roles = "Trader,Admin")]
[Route("api/[controller]")]
public class ReportsController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public ReportsController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>Hot matches volume and house P&L report powered by Dapper raw T-SQL.</summary>
    [HttpGet("hot-matches")]
    public async Task<IActionResult> GetHotMatches()
    {
        var report = await _bettingService.GetHotMatchReportsAsync();
        return Ok(report);
    }
}
