using Microsoft.AspNetCore.Mvc;
using MiniSportsbook.Api.Models;
using MiniSportsbook.Api.Services;

namespace MiniSportsbook.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MatchesController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public MatchesController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>取得所有賽事與即時賠率</summary>
    [HttpGet]
    public async Task<IActionResult> GetMatches()
    {
        var matches = await _bettingService.GetMatchesAsync();
        return Ok(matches);
    }
}

[ApiController]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public UsersController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>取得會員資料與餘額</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetUser(int id)
    {
        var user = await _bettingService.GetUserAsync(id);
        return Ok(new { user.Id, user.Username, user.Balance, user.CreatedAt });
    }

    /// <summary>模擬儲值（方便測試下注）</summary>
    [HttpPost("{id:int}/topup")]
    public async Task<IActionResult> TopUp(int id, [FromBody] TopUpRequest request)
    {
        var user = await _bettingService.TopUpAsync(id, request.Amount);
        return Ok(new { user.Id, user.Username, user.Balance });
    }
}

[ApiController]
[Route("api/[controller]")]
public class BetsController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public BetsController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>下注（含冪等鍵防重複扣款、Transaction 與樂觀鎖防併發超扣）</summary>
    [HttpPost]
    public async Task<IActionResult> PlaceBet([FromBody] PlaceBetRequest request)
    {
        var bet = await _bettingService.PlaceBetAsync(request);
        return Created($"/api/bets/{bet.Id}", bet);
    }

    /// <summary>查詢會員的歷史注單</summary>
    [HttpGet]
    public async Task<IActionResult> GetUserBets([FromQuery] int userId = 1)
    {
        var bets = await _bettingService.GetUserBetsAsync(userId);
        return Ok(bets);
    }
}

[ApiController]
[Route("api/admin/matches")]
public class AdminController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public AdminController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>控盤：調整賽事賠率或切換 Open / Locked 封盤狀態</summary>
    [HttpPut("{id:int}/odds")]
    public async Task<IActionResult> UpdateOdds(int id, [FromBody] UpdateOddsRequest request)
    {
        var match = await _bettingService.UpdateOddsAsync(id, request);
        return Ok(match);
    }

    /// <summary>控盤：開獎並批次結算派彩</summary>
    [HttpPost("{id:int}/settle")]
    public async Task<IActionResult> SettleMatch(int id, [FromBody] SettleMatchRequest request)
    {
        var summary = await _bettingService.SettleMatchAsync(id, request);
        return Ok(summary);
    }
}

[ApiController]
[Route("api/[controller]")]
public class ReportsController : ControllerBase
{
    private readonly IBettingService _bettingService;
    public ReportsController(IBettingService bettingService) => _bettingService = bettingService;

    /// <summary>熱門賽事投注與損益報表（使用 Dapper 原生 SQL 查詢）</summary>
    [HttpGet("hot-matches")]
    public async Task<IActionResult> GetHotMatches()
    {
        var report = await _bettingService.GetHotMatchReportsAsync();
        return Ok(report);
    }
}
