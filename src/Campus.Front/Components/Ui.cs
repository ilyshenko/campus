using System.Globalization;
using Campus.Domain;

namespace Campus.Front.Components;

public static class Ui
{
    public static readonly Dictionary<string,string> Sections = new() { ["overview"]="Обзор",["rooms"]="Аудитории",["resources"]="Материальные ресурсы",["software"]="Программное обеспечение",["people"]="Ответственные лица",["events"]="Журнал изменений" };
    public static readonly Dictionary<string,string> Types = new() { ["lecture"]="Лекционная",["computer"]="Компьютерный класс",["lab"]="Лаборатория",["seminar"]="Семинарская" };
    public static readonly Dictionary<string,string> Conditions = new() { ["working"]="Исправен",["repair"]="Требует ремонта",["retired"]="Списан" };
    public static readonly Dictionary<string,string> Licenses = new() { ["commercial"]="Коммерческая",["free"]="Свободная",["academic"]="Академическая" };
    public static readonly Dictionary<string,string> EntityNames = new() { ["rooms"]="Аудитория",["resources"]="Материальный ресурс",["software"]="Программное обеспечение",["people"]="Ответственное лицо" };
    public static string ConditionTone(string condition) => condition switch { "working"=>"success","repair"=>"warning",_=>"neutral" };
    public static int Days(SoftwareView s) => DateOnly.TryParseExact(s.Expires,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date) ? date.DayNumber-DateOnly.FromDateTime(DateTime.Today).DayNumber : int.MaxValue;
    public static string LicenseStatus(SoftwareView s) => Days(s)<0?"Истекла":Days(s)<=30?"Скоро истекает":"Действует";
    public static string LicenseTone(SoftwareView s) => Days(s)<0?"danger":Days(s)<=30?"warning":"success";
    public static string Date(string value) => DateOnly.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)?date.ToString("dd.MM.yyyy"):"Бессрочная";
    public static string Initials(string name) => string.Concat(name.Split(' ',StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s=>s[..1]));
    public static string N(double value) => value.ToString("N0",CultureInfo.GetCultureInfo("ru-RU"));
}
