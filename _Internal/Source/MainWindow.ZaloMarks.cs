using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// Zalo keeps no unread count in its title, so its marks are read from the page: small numbers on red,
// or number icons. Zalo may rest only after the marks were seen to rise with a real message on this PC.
// Until then the log says which marks changed: tag, class and colour, and a number only when it stands
// on a coloured mark. Names and message text never leave the page.
public partial class MainWindow
{
    // The total and each conversation carry a mark, so the sum says whether something arrived, not how many.
    private const string ZaloUnreadScript =
        "(()=>{let sum=0;for(const e of document.querySelectorAll('span,div,i,em,b,p')){if(e.childElementCount)continue;" +
        "const icon=/(?:^|\\s)fa-(\\d{1,2})(?:plus)?_/.exec(e.getAttribute('class')||'');if(icon){sum+=+icon[1];continue}" +
        "const m=/^(\\d{1,3})\\+?$/.exec((e.textContent||'').trim());if(!m)continue;let n=e;for(let k=0;n&&k<3;k++,n=n.parentElement){" +
        "const c=/rgba?\\((\\d+), (\\d+), (\\d+)(?:, ([\\d.]+))?\\)/.exec(getComputedStyle(n).backgroundColor);" +
        "if(c&&+c[1]>180&&+c[2]<110&&+c[3]<110&&(c[4]===undefined||+c[4]>.5)){sum+=+m[1];break}}}return sum})()";

    private const string ZaloMarksScript =
        "(()=>{const out=[];for(const e of document.querySelectorAll('body *')){if(out.length>=400)break;" +
        "const c=(e.getAttribute('class')||'').replace(/[^\\w\\- ]/g,'').slice(0,90);" +
        "const t=e.childElementCount?'':(e.textContent||'').trim(),n=/^\\d{1,3}\\+?$/.test(t);" +
        "if(!n&&!/unread|badge|noti|count|(^|[ -])num|(^| )fa-\\d|red/i.test(c))continue;" +
        "const s=getComputedStyle(e),b=s.backgroundColor,clear=/^rgba\\(.*, 0\\)$/.test(b);" +
        "out.push([e.tagName.toLowerCase(),c,clear?'':b,n?(clear?'#':t):t?'text':''].join('|'))}return out})()";

    private static readonly TimeSpan ZaloNoteEvery = TimeSpan.FromMinutes(1);
    private const int ZaloReportLimit = 6;
    private DateTimeOffset _zaloNotedAt = DateTimeOffset.MinValue;
    private int? _zaloSumBefore;
    private string[] _zaloMarksBefore = Array.Empty<string>();
    private int _zaloReports;

    // What the page looks like while nothing happens, to compare with after a message.
    private async Task NoteZaloMarksAsync(DateTimeOffset now)
    {
        if (_settings.ZaloUnreadReadable || !_settings.ChatRestEnabled || !ChatAlertsKeepAlive(MiniSite.Zalo) || now - _zaloNotedAt < ZaloNoteEvery ||
            !IsSiteInitialized(MiniSite.Zalo) || GetWebView(MiniSite.Zalo).CoreWebView2 is not { IsSuspended: false } core)
            return;
        _zaloNotedAt = now;
        _zaloMarksBefore = await ReadZaloMarksAsync(core);
        _zaloSumBefore = await ReadUnreadAsync(MiniSite.Zalo, core);
    }

    private async Task<string[]> ReadZaloMarksAsync(CoreWebView2 core)
    {
        try { return JsonSerializer.Deserialize<string[]>(await AskPageAsync(core, ZaloMarksScript)) ?? Array.Empty<string>(); }
        catch (JsonException) { return Array.Empty<string>(); }
    }

    // After a Zalo notification. A rise proves the marks; none at all later on withdraws the proof,
    // because a changed page must not silence Zalo.
    private async Task ProveZaloCountAsync(TimeSpan? wait = null)
    {
        if (_chatChecking == MiniSite.Zalo)
            return;
        int? before = _zaloSumBefore;
        string[] marksBefore = _zaloMarksBefore;
        await Task.Delay(wait ?? TimeSpan.FromSeconds(6));
        if (_isExiting || IsBeingRead(MiniSite.Zalo) || !IsSiteInitialized(MiniSite.Zalo) || GetWebView(MiniSite.Zalo).CoreWebView2 is not { } core)
            return;
        int sum = await ReadUnreadAsync(MiniSite.Zalo, core);
        bool was = _settings.ZaloUnreadReadable;
        bool readable = was ? sum > 0 : before is { } old && sum > old;
        if (IsBeingRead(MiniSite.Zalo))
            return;
        if (readable != was)
        {
            _settings.ZaloUnreadReadable = readable;
            _settings.Save();
            AppLogger.Info("NOTIFY", $"Zalo unread marks | readable={readable} | before={before} | after={sum}");
        }
        else if (!readable && before is not null && _zaloReports < ZaloReportLimit)
        {
            _zaloReports++;
            string changed = string.Join(" ; ", ChangedMarks(marksBefore, await ReadZaloMarksAsync(core)));
            AppLogger.Info("NOTIFY", $"Zalo unread marks | readable=False | before={before} | after={sum} | changed={(changed.Length > 2500 ? changed[..2500] : changed)}");
        }
    }

    // "+1 i|fa fa-1_24||" for every kind of mark there are now more or fewer of.
    internal static string[] ChangedMarks(string[] before, string[] after)
    {
        Dictionary<string, int> difference = after.GroupBy(mark => mark).ToDictionary(group => group.Key, group => group.Count());
        foreach (string mark in before)
            difference[mark] = difference.GetValueOrDefault(mark) - 1;
        return difference.Where(item => item.Value != 0).OrderByDescending(item => item.Value)
            .Select(item => $"{item.Value:+0;-0} {item.Key}").ToArray();
    }
}
