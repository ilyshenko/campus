using System.Security.Claims;
using System.Globalization;
using Microsoft.JSInterop;
using Campus.Domain;
using Microsoft.AspNetCore.Components;

namespace Campus.Front.Components.Pages;

public partial class Home : IDisposable
{
    private InventorySnapshot _state = InventorySnapshot.Empty;
    private ClaimsPrincipal _user = new();
    private bool _loading = true, _menuOpen, _saving;
    private string _page = "overview", _search = "", _category = "", _condition = "", _roomFilter = "", _building = "", _type = "", _license = "", _validity = "";
    private int? _capacity;
    private string _modal = "", _entity = "", _error = "", _deleteError = "", _toast = "", _dialogToOpen = "";
    private RoomView? _selectedRoom;
    private RecordInput _input = new();
    private CancellationTokenSource? _toastCancellation;
    private static readonly Dictionary<string,string> NavItems = new() { ["overview"]="grid",["rooms"]="room",["resources"]="monitor",["software"]="software",["people"]="people",["events"]="journal" };
    private static readonly Dictionary<string,string> Categories = new() { [""]="Все ресурсы",["equipment"]="Оборудование",["furniture"]="Мебель" };
    private bool CanEdit => _user.IsInRole("admin") && Sessions.IsValid(_user.FindFirstValue("session"));
    private string Title => _page=="overview" ? "Всё для учебного процесса" : Ui.Sections[_page];
    private string Subtitle => _page switch {
        "overview"=>"Единое пространство для учёта аудиторий и материальных ресурсов.",
        "rooms"=>"Паспорта помещений, оснащение и ответственные сотрудники.",
        "resources"=>"Учитывайте имущество, меняйте состояние и размещение.",
        "software"=>"Лицензии, сроки действия и установки на оборудовании.",
        "people"=>"Сотрудники, за которыми закреплены аудитории и имущество.",
        _=>"Последние 50 операций с данными кампуса."
    };
    private int AttentionCount => _state.Resources.Count(r=>r.Condition=="repair")+_state.Software.Count(s=>Ui.Days(s)<=30);
    private string Blocked => _entity=="rooms"&&_state.People.Count==0?"Сначала добавьте ответственное лицо.":_entity=="resources"&&_state.Rooms.Count==0?"Сначала добавьте аудиторию.":"";
    private RoomView? Room(Guid id) => _state.Rooms.Find(r=>r.Id==id);
    private IEnumerable<ResourceView> RoomResources(Guid id) => _state.Resources.Where(r=>r.RoomId==id);
    private IEnumerable<SoftwareView> RoomSoftware(Guid id) => _state.Software.Where(s=>s.EquipmentIds.Any(e=>RoomResources(id).Any(r=>r.Id==e)));
    private bool Match(params string?[] values) => string.Join(" ",values).Contains(_search.Trim(),StringComparison.OrdinalIgnoreCase);
    private IEnumerable<RoomView> FilteredRooms => _state.Rooms.Where(r=>(string.IsNullOrEmpty(_building)||r.Building==_building)&&(string.IsNullOrEmpty(_type)||r.Type==_type)&&(_capacity is null||r.Capacity>=_capacity)&&Match(r.Number,r.Building,Ui.Types[r.Type],_state.People.Find(p=>p.Id==r.PersonId)?.Name,string.Join(" ",RoomResources(r.Id).Select(a=>a.Name)),string.Join(" ",RoomSoftware(r.Id).Select(s=>s.Name))));
    private IEnumerable<ResourceView> FilteredResources => _state.Resources.Where(r=>(_category==""||r.Category==_category)&&(_condition==""||r.Condition==_condition)&&(_roomFilter==""||r.RoomId.ToString()==_roomFilter)&&Match(r.Name,r.Inventory,r.Model,r.Material,Room(r.RoomId)?.Number,Room(r.RoomId)?.Building));
    private IEnumerable<SoftwareView> FilteredSoftware => _state.Software.Where(s=>(_license==""||s.License==_license)&&(_validity==""||(_validity=="attention"&&Ui.Days(s)<=30)||(_validity=="valid"&&Ui.Days(s)>30))&&Match(s.Name,s.Version,Ui.Licenses[s.License]));
    private IEnumerable<PersonView> FilteredPeople => _state.People.Where(p=>Match(p.Name,p.Position,p.Phone));

    protected override async Task OnInitializedAsync()
    {
        _user = (await Authentication.GetAuthenticationStateAsync()).User;
        if (!await CheckAccess()) return;
        _state = await Repository.GetSnapshotAsync();
        _loading = false;
    }
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_dialogToOpen.Length==0) return;
        var id=_dialogToOpen; _dialogToOpen="";
        await JS.InvokeVoidAsync("campus.showDialog",id);
    }
    private async Task<bool> CheckAccess(bool write = false)
    {
        _user = (await Authentication.GetAuthenticationStateAsync()).User;
        if (_user.Identity?.IsAuthenticated != true || !Sessions.IsValid(_user.FindFirstValue("session")))
        { Navigation.NavigateTo("/login",forceLoad:true); return false; }
        if (write && !CanEdit) { Notify("Изменение данных доступно сотруднику МТО"); return false; }
        return true;
    }
    private void Go(string page) { _page=page; Reset(); _menuOpen=false; }
    private void Reset() { _search=""; _category=""; _condition=""; _roomFilter=""; _building=""; _type=""; _license=""; _validity=""; _capacity=null; }
    private async Task Reload() { if(await CheckAccess()) { _state=await Repository.GetSnapshotAsync(); Notify("Данные обновлены"); } }
    private void Add() { if(!CanEdit)return; if(_page=="overview") {_modal="choose";_dialogToOpen="modal";} else OpenRecord(_page,null); }
    private void OpenResource(Guid id) => OpenRecord("resources",id);
    private void OpenRoom(Guid id) { _selectedRoom=Room(id);_modal="room";_dialogToOpen="modal"; }
    private void OpenRecord(string entity,Guid? id)
    {
        if(!Ui.EntityNames.ContainsKey(entity)||id is null&&!CanEdit)return;
        _entity=entity;_modal="edit";_error="";_input=new RecordInput {Id=id};
        if(id is not null) {
            if(entity=="people"&&_state.People.Find(r=>r.Id==id) is {} p) _input=new(){Id=id,Name=p.Name,Position=p.Position,Phone=p.Phone};
            if(entity=="rooms"&&_state.Rooms.Find(r=>r.Id==id) is {} r) _input=new(){Id=id,Number=r.Number,Building=r.Building,Type=r.Type,Capacity=r.Capacity,Area=r.Area,PersonId=r.PersonId};
            if(entity=="resources"&&_state.Resources.Find(r=>r.Id==id) is {} a) _input=new(){Id=id,Name=a.Name,Inventory=a.Inventory,Category=a.Category,Condition=a.Condition,Commissioned=a.Commissioned,RoomId=a.RoomId,Model=a.Model,Serial=a.Serial,Material=a.Material,Dimensions=a.Dimensions};
            if(entity=="software"&&_state.Software.Find(r=>r.Id==id) is {} s) _input=new(){Id=id,Name=s.Name,Version=s.Version,License=s.License,Expires=s.Expires,EquipmentIds=[..s.EquipmentIds]};
        }
        _dialogToOpen="modal";
    }
    private async Task Close() { if(_saving)return;await JS.InvokeVoidAsync("campus.closeDialog","modal");_modal=""; }
    private void ToggleEquipment(Guid id,ChangeEventArgs args) { if(args.Value is true) {if(!_input.EquipmentIds.Contains(id))_input.EquipmentIds.Add(id);}else _input.EquipmentIds.Remove(id); }
    private async Task Save()
    {
        if(_saving||!await CheckAccess(write:true))return;
        _saving=true;_error="";
        try { await Repository.SaveAsync(_entity,_input);_state=await Repository.GetSnapshotAsync();await JS.InvokeVoidAsync("campus.closeDialog","modal");_modal="";Notify("Изменения сохранены"); }
        catch(DomainException e) {_error=e.Message;}
        catch(Exception) {_error="Не удалось сохранить данные. Повторите попытку.";}
        finally {_saving=false;}
    }
    private void AskDelete() { _deleteError="";_dialogToOpen="confirmation"; }
    private async Task CancelDelete() { if(!_saving)await JS.InvokeVoidAsync("campus.closeDialog","confirmation"); }
    private async Task Delete()
    {
        if(_saving||_input.Id is null||!await CheckAccess(write:true))return;
        _saving=true;_deleteError="";
        try { await Repository.DeleteAsync(_entity,_input.Id.Value);_state=await Repository.GetSnapshotAsync();await JS.InvokeVoidAsync("campus.closeDialog","confirmation");await JS.InvokeVoidAsync("campus.closeDialog","modal");_modal="";Notify("Запись удалена"); }
        catch(DomainException e){_deleteError=e.Message;}
        catch(Exception){_deleteError="Не удалось удалить запись. Повторите попытку.";}
        finally{_saving=false;}
    }
    private static string ActionLabel(string action) => action switch {"created"=>"Запись добавлена","updated"=>"Запись изменена","deleted"=>"Запись удалена",_=>"База заполнена для демонстрации"};
    private static string ChoiceDescription(string entity) => entity switch {"rooms"=>"Помещение и его назначение","resources"=>"Оборудование или мебель","software"=>"Лицензия и установки",_=>"Сотрудник университета"};
    private void Notify(string text)
    {
        _toast=text;_toastCancellation?.Cancel();_toastCancellation?.Dispose();_toastCancellation=new();
        _=ClearToast(_toastCancellation.Token);
    }
    private async Task ClearToast(CancellationToken token)
    {
        try {await Task.Delay(4000,token);await InvokeAsync(()=>{_toast="";StateHasChanged();});}
        catch(OperationCanceledException) { }
    }
    private async Task Export()
    {
        if(!await CheckAccess())return;
        List<string[]> rows = _page switch {
            "rooms"=> [new[]{"Аудитория","Корпус","Тип","Вместимость","Площадь","Ответственный"},..FilteredRooms.Select(r=>new[]{r.Number,r.Building,Ui.Types[r.Type],r.Capacity.ToString(),r.Area.ToString(CultureInfo.InvariantCulture),_state.People.Find(p=>p.Id==r.PersonId)?.Name??""})],
            "software"=> [new[]{"Наименование","Версия","Лицензия","Окончание","Установок"},..FilteredSoftware.Select(s=>new[]{s.Name,s.Version,Ui.Licenses[s.License],s.Expires.Length>0?s.Expires:"Бессрочная",s.EquipmentIds.Count.ToString()})],
            "people"=> [new[]{"ФИО","Должность","Телефон"},..FilteredPeople.Select(p=>new[]{p.Name,p.Position,p.Phone})],
            _=> [new[]{"Наименование","Инвентарный номер","Категория","Состояние","Аудитория","Корпус","Дата ввода"},..(_page=="overview"?_state.Resources:FilteredResources).Select(r=>new[]{r.Name,r.Inventory,r.Category=="equipment"?"Оборудование":"Мебель",Ui.Conditions[r.Condition],Room(r.RoomId)?.Number??"",Room(r.RoomId)?.Building??"",r.Commissioned})]
        };
        static string Escape(string value) {if(value.Length>0&&"=+-@\t\r".Contains(value[0]))value="'"+value;return "\""+value.Replace("\"","\"\"")+"\"";}
        var csv=string.Join("\r\n",rows.Select(row=>string.Join(';',row.Select(Escape))));
        await JS.InvokeVoidAsync("campus.download",$"Кампус-{Ui.Sections[_page]}-{DateTime.Today:yyyy-MM-dd}.csv",csv);Notify("CSV-файл сформирован");
    }
    public void Dispose() { _toastCancellation?.Cancel();_toastCancellation?.Dispose();GC.SuppressFinalize(this); }
}
