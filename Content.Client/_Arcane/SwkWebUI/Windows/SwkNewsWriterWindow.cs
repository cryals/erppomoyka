using System.Globalization;
using System.Numerics;
using Content.Client.Localizations;
using Content.Shared._Arcane.MassMedia;
using Content.Shared.MassMedia.Components;
using Content.Shared.MassMedia.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkNewsWriterWindow : SwkWindow
{
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private NewsWriterBoundUserInterfaceState? _news;
    private NewsDiscussionUpdateMessage? _discussion;
    private NewsDiscussionComment[] _comments = [];
    private int _selected;
    private int _page;
    private TimeSpan? _deadline;
    private bool _busy;
    private bool _waitingForDraft;
    private int _editor;
    private string? _preview;

    public event Action<BoundUserInterfaceMessage>? Command;

    public SwkNewsWriterWindow() : base("news_writer", new Vector2(640, 590), new Vector2(435, 335))
    {
        Title = Loc.GetString("news-write-ui-default-title");
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += RefreshLocale;
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= RefreshLocale;
        base.ExitedTree();
    }

    private void RefreshLocale(CultureInfo before, CultureInfo after)
    {
        Title = Loc.GetString("news-write-ui-default-title");
        Publish();
    }

    public void UpdateNews(NewsWriterBoundUserInterfaceState news)
    {
        _news = news;
        if (_waitingForDraft)
        {
            _waitingForDraft = false;
            _editor++;
        }
        if (_selected != 0 && !Array.Exists(news.Articles, item => item.DiscussionId == _selected))
            CloseDiscussion();
        Publish();
    }

    public void UpdateDiscussion(NewsDiscussionUpdateMessage update)
    {
        if (_selected <= 0 || update.ArticleId != _selected)
            return;
        if (update.OpenResult == NewsDiscussionOpenResult.RateLimited)
        {
            _busy = true;
            _deadline = null;
        }
        else
        {
            if (update.OpenResult == NewsDiscussionOpenResult.Loaded)
            {
                _deadline = null;
                _busy = false;
            }
            _discussion = update;
            if (update.Comments != null)
                _comments = update.Comments;
        }
        Publish();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_deadline is not { } deadline || _timing.RealTime < deadline)
            return;
        _deadline = null;
        _busy = true;
        Publish();
    }

    private void CloseDiscussion()
    {
        if (_selected > 0)
            Request(NewsDiscussionAction.Close);
        _discussion = null;
        _comments = [];
        _deadline = null;
        _selected = 0;
        _busy = false;
    }

    private void Request(NewsDiscussionAction action, int value = 0, bool enabled = false)
    {
        Command?.Invoke(new NewsWriterDiscussionMessage(new NewsDiscussionRequest(_selected, action, value, enabled)));
    }

    private void OpenPage(int page)
    {
        _page = page;
        _busy = false;
        _deadline = _timing.RealTime + TimeSpan.FromSeconds(3);
        Request(NewsDiscussionAction.Open, page);
        Publish();
    }

    private static int Pages(NewsDiscussionUpdateMessage discussion)
    {
        const int size = NewsDiscussionLimits.PageSize;
        return Math.Max(1, (discussion.CommentCount + size - 1) / size);
    }

    private void Publish()
    {
        if (_news is not { } news)
            return;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "news_writer")
            .Property("data").StartObject()
            .Prop("enabled", news.PublishEnabled)
            .Prop("remaining", Math.Max(0, (news.NextPublish - _timing.CurTime).TotalSeconds))
            .Prop("editor", _editor).Prop("requesting", _waitingForDraft)
            .Prop("draftTitle", news.DraftTitle).Prop("draftContent", news.DraftContent)
            .Prop("maxTitle", SharedNewsSystem.MaxTitleLength).Prop("maxContent", SharedNewsSystem.MaxContentLength)
            .Prop("count", Loc.GetString("news-write-ui-article-count-text", ("count", news.Articles.Length)))
            .Prop("empty", Loc.GetString("news-read-ui-not-found-text"))
            .Prop("selected", _selected).Prop("loading", _deadline != null).Prop("busy", _busy)
            .Property("labels").StartObject()
            .Prop("confirm", Loc.GetString("generic-confirm"))
            .Prop("limit", Loc.GetString("news-writer-text-length-exceeded"));
        foreach (var key in new[] { "delete", "publish", "create", "cancel", "save", "preview", "footer" })
            writer.Prop(key, Loc.GetString($"news-write-ui-{key}-text"));
        foreach (var key in new[] { "new-article", "article-name-label" })
            writer.Prop(key, Loc.GetString($"news-write-ui-{key}"));
        foreach (var key in new[] { "discussion", "loading", "newer", "older", "open-retry", "open-busy", "lock", "unlock" })
            writer.Prop(key, Loc.GetString($"arcane-news-{key}"));
        writer.EndObject().Property("articles").StartArray();
        for (var i = news.Articles.Length - 1; i >= 0; i--)
        {
            var article = news.Articles[i];
            writer.StartObject().Prop("index", i).Prop("id", article.DiscussionId)
                .Prop("title", FormattedMessage.FromMarkupPermissive(article.Title).ToString())
                .Prop("author", article.Author ?? Loc.GetString("news-read-ui-no-author"))
                .Prop("time", article.ShareTime.ToString(@"hh\:mm\:ss")).EndObject();
        }
        writer.EndArray().Property("help").StartArray();
        SwkDocumentMarkup.Write(writer, FormattedMessage.FromMarkupPermissive(Loc.GetString("news-write-ui-richtext-tooltip")));
        writer.EndArray();
        if (_preview != null)
        {
            writer.Property("preview").StartArray();
            SwkDocumentMarkup.Write(writer, FormattedMessage.FromMarkupPermissive(_preview));
            writer.EndArray();
        }
        if (_discussion is { } discussion)
            WriteThread(writer, discussion);
        PushStateJson(writer.EndObject().EndObject().ToString());
    }

    private void WriteThread(SwkJsonWriter writer, NewsDiscussionUpdateMessage discussion)
    {
        var count = discussion.CommentCount;
        var pages = Pages(discussion);
        var status = discussion.Locked ? "arcane-news-locked" : count == 0 ? "arcane-news-no-comments" :
            count >= NewsDiscussionLimits.CommentsPerArticle ? "arcane-news-full" : null;
        writer.Property("thread").StartObject()
            .Prop("status", status == null ? null : Loc.GetString(status))
            .Prop("count", Loc.GetString("arcane-news-comment-count", ("count", count)))
            .Prop("moderate", discussion.CanModerate).Prop("locked", discussion.Locked)
            .Prop("page", discussion.Page).Prop("pages", pages)
            .Prop("pager", Loc.GetString("arcane-news-pages", ("page", discussion.Page + 1), ("count", pages)))
            .Property("reactions").StartArray();
        string[] keys = ["up", "down", "laugh", "surprise", "heart"];
        for (var i = 0; i < Math.Min(keys.Length, discussion.Counts.Length); i++)
        {
            writer.StartObject().Prop("count", discussion.Counts[i])
                .Prop("title", Loc.GetString($"arcane-news-reaction-{keys[i]}"))
                .Prop("selected", (discussion.Selected & (1 << i)) != 0).EndObject();
        }
        writer.EndArray().Property("comments").StartArray();
        foreach (var comment in _comments)
        {
            writer.StartObject().Prop("id", comment.Id).Prop("text", comment.Text)
                .Prop("author", comment.AuthorIdentity?.Localize() ?? comment.Author)
                .Prop("time", comment.Time.ToString(@"hh\:mm\:ss")).EndObject();
        }
        writer.EndArray().EndObject();
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _news is not { } news)
            return;

        if (action == "create" && news.PublishEnabled && !_waitingForDraft)
        {
            _waitingForDraft = true;
            _preview = null;
            Publish();
            Command?.Invoke(new NewsWriterRequestDraftMessage());
            return;
        }

        if (action is "draft" or "publish" or "preview" or "edit")
        {
            var title = payload.GetString("title");
            var content = payload.GetString("content");
            if (title.Length > SharedNewsSystem.MaxTitleLength || content.Length > SharedNewsSystem.MaxContentLength)
                return;
            if (action == "draft")
                Command?.Invoke(new NewsWriterSaveDraftMessage(title, content));
            else if (action == "publish")
            {
                if (!news.PublishEnabled || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content))
                    return;
                Command?.Invoke(new NewsWriterPublishMessage(title.Trim(), content.Trim()));
                Command?.Invoke(new NewsWriterSaveDraftMessage("", ""));
            }
            else
            {
                _preview = action == "preview" ? content : null;
                Publish();
            }
            return;
        }

        var id = payload.GetInt("id", -1);
        var index = payload.GetInt("index", -1);
        if ((uint) index >= (uint) news.Articles.Length || news.Articles[index].DiscussionId != id)
            return;
        if (action == "delete")
            Command?.Invoke(new NewsWriterDeleteMessage(index) { DiscussionId = id });
        if (action == "discussion" && id > 0)
        {
            var closing = _selected == id;
            CloseDiscussion();
            if (closing)
                Publish();
            else
            {
                _selected = id;
                OpenPage(0);
            }
            return;
        }
        if (_selected != id || id <= 0 || _deadline != null)
            return;
        if (action == "retry" && _busy)
            OpenPage(_page);
        if (_discussion is not { } thread)
            return;
        var value = payload.GetInt("value", -1);
        if (action == "page" && value >= 0 && value < Pages(thread))
            OpenPage(value);
        if (!thread.CanModerate)
            return;
        if (action == "lock")
            Request(NewsDiscussionAction.SetLocked, enabled: !thread.Locked);
        if (action == "deleteComment" && Array.Exists(_comments, comment => comment.Id == value))
            Request(NewsDiscussionAction.DeleteComment, value);
    }
}
