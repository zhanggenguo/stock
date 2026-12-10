using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using StockQuery.Wpf.Navigation;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 信息来源目录 ViewModel：分类筛选 + 列表 + 增删改查，全部走 API（ADR-001）。
/// ADR-002 迁移同时修复：保存时提交全 6 字段（旧版只提交 3 字段导致分类/类型/重点内容丢失）。
/// </summary>
public sealed class InfoSourceViewModel : ViewModelBase
{
    private static readonly string[] TypeNames = { "网站", "组合", "模板", "笔记" };
    private static readonly string[] TypeValues = { "site", "combo", "template", "note" };

    private readonly IApiClient _api;
    private readonly IDialogService _dialogs;
    private List<InfoSource> _allRows = new();
    private long _selectedId;
    private string _selectedCategory = "全部分类";
    private InfoSource? _selectedInfoSource;
    private string _editCategory = "";
    private int _entryTypeIndex;
    private string _editSiteName = "";
    private string _editDescription = "";
    private string _editKeyContent = "";
    private string _editUrl = "";
    private string _saveButtonText = "保存";
    private string _hintText = "";
    private bool _isDeleteEnabled;

    public InfoSourceViewModel(IApiClient api, IDialogService dialogs)
    {
        _api = api;
        _dialogs = dialogs;

        LoadedCommand = new AsyncRelayCommand(_ => LoadListAsync(), ex => ReportError(ex.Message));
        AddCommand = new RelayCommand(_ => BeginAdd());
        CancelCommand = new RelayCommand(_ => CancelEdit());
        SaveCommand = new AsyncRelayCommand(_ => SaveAsync(), ex =>
        {
            ReportError(ex.Message);
            _dialogs.ShowMessage(ex.Message, "保存失败", MessageBoxImage.Error);
        });
        DeleteCommand = new AsyncRelayCommand(_ => DeleteAsync(), ex =>
        {
            ReportError(ex.Message);
            _dialogs.ShowMessage(ex.Message, "删除失败", MessageBoxImage.Error);
        });
        CloseCommand = new RelayCommand(_ => CloseRequested?.Invoke(this, EventArgs.Empty));
    }

    public ObservableCollection<string> Categories { get; } = new();
    public ObservableCollection<InfoSource> FilteredRows { get; } = new();
    public string[] EntryTypeOptions => TypeNames;

    public string SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (SetField(ref _selectedCategory, value)) ApplyFilter();
        }
    }

    public InfoSource? SelectedInfoSource
    {
        get => _selectedInfoSource;
        set
        {
            if (SetField(ref _selectedInfoSource, value) && value != null) FillFromSelection(value);
        }
    }

    public string EditCategory { get => _editCategory; set => SetField(ref _editCategory, value); }
    public int EntryTypeIndex { get => _entryTypeIndex; set => SetField(ref _entryTypeIndex, value); }
    public string EditSiteName { get => _editSiteName; set => SetField(ref _editSiteName, value); }
    public string EditDescription { get => _editDescription; set => SetField(ref _editDescription, value); }
    public string EditKeyContent { get => _editKeyContent; set => SetField(ref _editKeyContent, value); }
    public string EditUrl { get => _editUrl; set => SetField(ref _editUrl, value); }
    public string SaveButtonText { get => _saveButtonText; set => SetField(ref _saveButtonText, value); }
    public string HintText { get => _hintText; set => SetField(ref _hintText, value); }
    public bool IsDeleteEnabled { get => _isDeleteEnabled; set => SetField(ref _isDeleteEnabled, value); }

    public ICommand LoadedCommand { get; }
    public ICommand AddCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand CloseCommand { get; }

    public event EventHandler? CloseRequested;

    private async Task LoadListAsync()
    {
        try
        {
            _allRows = await _api.GetInfoSourcesAsync();
            RebuildFilterItems();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            ReportError(ex.Message);
            HintText = "加载失败：" + ex.Message;
            _dialogs.ShowMessage(ex.Message, "加载失败", MessageBoxImage.Error);
        }
    }

    private void RebuildFilterItems()
    {
        var categories = _allRows.Select(r => r.Category ?? "")
            .Where(c => c.Length > 0).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        Categories.Clear();
        Categories.Add("全部分类");
        foreach (var c in categories) Categories.Add(c);
        if (!Categories.Contains(_selectedCategory)) _selectedCategory = "全部分类";
    }

    private void ApplyFilter()
    {
        bool all = _selectedCategory == "全部分类";
        var rows = all
            ? _allRows
            : _allRows.Where(r => (r.Category ?? "") == _selectedCategory).ToList();
        FilteredRows.Clear();
        foreach (var r in rows) FilteredRows.Add(r);
        ClearEdit();
        HintText = "共 " + _allRows.Count + " 条，当前显示 " + rows.Count
            + " 条。选择一行可修改或删除；点“新增”后填写信息并保存。";
    }

    private static int TypeIndexOfValue(string value)
    {
        for (int i = 0; i < TypeValues.Length; i++)
            if (TypeValues[i] == value) return i;
        return 0;
    }

    private void ClearEdit()
    {
        _selectedId = 0;
        EditCategory = "";
        EntryTypeIndex = 0;
        EditSiteName = "";
        EditDescription = "";
        EditKeyContent = "";
        EditUrl = "";
        IsDeleteEnabled = false;
        SaveButtonText = "保存";
    }

    private void FillFromSelection(InfoSource item)
    {
        _selectedId = item.Id;
        EditCategory = item.Category ?? "";
        EntryTypeIndex = TypeIndexOfValue(item.EntryType ?? "");
        EditSiteName = item.SiteName ?? "";
        EditDescription = item.Description ?? "";
        EditKeyContent = item.KeyContent ?? "";
        EditUrl = item.Url ?? "";
        IsDeleteEnabled = true;
        SaveButtonText = "保存修改";
        HintText = "编辑模式：正在修改 ID " + item.Id + "，点“取消编辑”可还原。";
    }

    private void BeginAdd()
    {
        ClearEdit();
        SaveButtonText = "保存新增";
        HintText = "新增模式：填写分类、类型、名称等信息后点“保存新增”。网站类型必须填写网页地址。";
    }

    private void CancelEdit()
    {
        if (_selectedId > 0 && _selectedInfoSource != null) FillFromSelection(_selectedInfoSource);
        else ClearEdit();
        HintText = "已取消编辑。";
    }

    private async Task SaveAsync()
    {
        var item = new InfoSource
        {
            Id = _selectedId,
            Category = EditCategory.Trim(),
            EntryType = TypeValues[Math.Clamp(EntryTypeIndex, 0, TypeValues.Length - 1)],
            SiteName = EditSiteName.Trim(),
            Description = EditDescription.Trim(),
            KeyContent = EditKeyContent.Trim(),
            Url = EditUrl.Trim()
        };
        string message;
        if (_selectedId == 0)
            message = "已新增：" + (await _api.CreateInfoSourceAsync(item)).SiteName;
        else
            message = "已更新：" + (await _api.UpdateInfoSourceAsync(_selectedId, item)).SiteName;
        await LoadListAsync();
        HintText = message;
    }

    private async Task DeleteAsync()
    {
        if (_selectedId == 0)
        {
            _dialogs.ShowMessage("请先选择一行。", "提示");
            return;
        }
        if (!_dialogs.ConfirmYesNo("确认删除选中的信息来源？", "删除确认")) return;
        long id = _selectedId;
        await _api.DeleteInfoSourceAsync(id);
        await LoadListAsync();
        HintText = "已删除 ID " + id + "。";
    }
}
