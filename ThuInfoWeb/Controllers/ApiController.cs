using Microsoft.AspNetCore.Mvc;
using ThuInfoWeb.DBModels;
using ThuInfoWeb.Dtos;

namespace ThuInfoWeb.Controllers;

/// <summary>
///     The controller for RESTApi
/// </summary>
[Route("[controller]")]
[ApiController]
public class ApiController(
    Data data,
    VersionManager versionManager,
    FeedbackNoticeDispatcher feedbackNoticeDispatcher,
    TimeProvider timeProvider)
    : ControllerBase
{
    private readonly TimeProvider _timeProvider = timeProvider;
    /// <summary>
    ///     Get announce, get the latest announce simply by no query string(just get /api/announce). If needed, you should only
    ///     enter id or page at one time.
    /// </summary>
    /// <param name="id">if entered, this will return single value</param>
    /// <param name="page">if entered, this will return up to 5 values in an array.</param>
    /// <param name="version">if entered, this will filter the announcement by version, only return those visible to this version.</param>
    /// <returns>In json format.</returns>
    [Route("Announce")]
    public async Task<IActionResult> Announce([FromQuery] int? id, [FromQuery] int? page, [FromQuery] string? version)
    {
        if (page <= 0)
            return BadRequest("page必须是正整数");

        version ??= "0.0.0";

        if (!version.IsValidVersionNumber())
            return BadRequest("version必须是有效的版本号格式，格式为x.x.x");

        if (page is not null)
        {
            var a = await data.GetActiveAnnouncesAsync((int)page, 5, version);
            return Ok(a);
        }
        else
        {
            var a = await data.GetActiveAnnounceAsync(id);
            return Ok(a);
        }
    }

    /// <summary>
    ///     Create a feedback
    /// </summary>
    /// <param name="dto">a json, has content, appversion, os, nickname(optional)</param>
    /// <returns></returns>
    [Route("Feedback")]
    [HttpPost]
    public async Task<IActionResult> Feedback(FeedbackDto dto)
    {
        var feedback = new Feedback
        {
            AppVersion = dto.AppVersion,
            Content = dto.Content,
            CreatedTime = _timeProvider.GetLocalNow().DateTime,
            OS = dto.OS.ToLowerInvariant(),
            Contact = dto.Contact,
            PhoneModel = dto.PhoneModel
        };
        var result = await data.CreateFeedbackAsync(feedback);
        if (result != 1)
        {
            return BadRequest();
        }

        feedbackNoticeDispatcher.TryEnqueue(
            $"收到新反馈\n{dto.Content}\n请前往http://app.cs.tsinghua.edu.cn/Home/Feedback回复");
        return Created("Api/Feedback", null);
    }

    [Route("RepliedFeedback")]
    public async Task<IActionResult> RepliedFeedback()
    {
        return Ok((await data.GetAllRepliedFeedbacksAsync())
            .Select(x => new
            {
                content = x.Content,
                reply = x.Reply,
                replierName = x.ReplierName,
                repliedTime = x.RepliedTime
            }).ToList());
    }

    /// <summary>
    ///     Get the url content of Wechat group QRCode.
    /// </summary>
    /// <returns>The url string, NOT in json format.</returns>
    [Route("QRCode")]
    public async Task<IActionResult> QRCode()
    {
        return Ok((await data.GetMiscAsync())?.QrCodeContent ?? "");
    }

    /// <summary>
    ///     Redirect to the latest hosted APK.
    /// </summary>
    /// <returns></returns>
    [Route("Apk")]
    public IActionResult Apk()
    {
        var downloadUrl = versionManager.GetCurrentVersion(VersionManager.OS.Android).DownloadUrl;
        return string.IsNullOrWhiteSpace(downloadUrl) ? NotFound() : Redirect(downloadUrl);
    }

    [Route("Socket")]
    public async Task<IActionResult> Socket([FromQuery] int? sectionId)
    {
        if (sectionId is null)
            return Ok(new List<SocketDto>());

        return Ok((await data.GetSocketsAsync((int)sectionId)).Select(x => new SocketDto
        {
            CreatedTime = x.CreatedTime,
            SeatId = x.SeatId,
            SectionId = x.SectionId,
            UpdatedTime = x.UpdatedTime,
            Status = Parse(x.Status)
        }).ToList());

        static string Parse(Socket.SocketStatus status)
        {
            return status switch
            {
                DBModels.Socket.SocketStatus.Available => "available",
                DBModels.Socket.SocketStatus.Unavailable => "unavailable",
                _ => "unknown"
            };
        }
    }

    /* [HttpPost]
    [Route("Socket")]
    public async Task<IActionResult> Socket(SocketDto dto)
    {
        var result = await data.UpdateSocketAsync(dto.SeatId ?? 0, dto.IsAvailable ?? false);
        if (result != 1)
            return BadRequest();
        return Ok();
    } */

    [Route("Version/{os}")]
    public IActionResult Version([FromRoute] string os)
    {
        if (string.Equals(os, "android", StringComparison.OrdinalIgnoreCase))
            return Ok(versionManager.GetCurrentVersion(VersionManager.OS.Android));
        if (string.Equals(os, "ios", StringComparison.OrdinalIgnoreCase))
            return Ok(new VersionDto { VersionName = "0.0.0", DownloadUrl = VersionManager.IosStoreUrl });
        if (string.Equals(os, "harmony", StringComparison.OrdinalIgnoreCase))
            return Ok(new VersionDto { VersionName = "0.0.0", DownloadUrl = AppGalleryVersionSource.StoreUrl });
        return BadRequest("Unsupported operating system.");
    }

    [HttpGet("Store-Version/{os}")]
    public IActionResult StoreVersion([FromRoute] string os)
    {
        var version = os.ToLowerInvariant() switch
        {
            "ios" => versionManager.GetCurrentVersion(VersionManager.OS.IOS),
            "harmony" => versionManager.GetCurrentHarmonyStoreVersion(),
            _ => null
        };
        return string.IsNullOrEmpty(version?.VersionName) ? NotFound() : Ok(version);
    }

    [HttpGet("DeepSeekModels")]
    public async Task<IActionResult> DeepSeekModels()
    {
        return Ok(DeepSeekModelNames.Parse((await data.GetMiscAsync())?.DeepSeekModels));
    }

    [Route("CardIVersion")]
    public async Task<IActionResult> CardIVersion()
    {
        return Ok(new { Version = (await data.GetMiscAsync())?.CardIVersion ?? -1 });
    }

    [Route("SchoolCalendarYear")]
    public async Task<IActionResult> SchoolCalendarYear()
    {
        return Ok(new { Year = (await data.GetMiscAsync())?.SchoolCalendarYear ?? -1 });
    }

    [Route("JieliWashers")]
    public async Task<IActionResult> JieliWashers([FromQuery] string? building)
    {
        var washers = await data.GetJieliWashersAsync(building);
        return Ok(washers.ToDictionary(w => w.Id, w => w.Name));
    }
}
