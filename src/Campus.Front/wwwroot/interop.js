// Только браузерные операции: фокус модального окна и загрузка файла.
window.campus = {
  showDialog(id) { const el=document.getElementById(id); if(el && !el.open) el.showModal(); },
  closeDialog(id) { document.getElementById(id)?.close(); },
  download(name, text) {
    const url=URL.createObjectURL(new Blob(['\uFEFF'+text],{type:'text/csv;charset=utf-8'}));
    const link=document.createElement('a'); link.href=url; link.download=name; link.click();
    setTimeout(()=>URL.revokeObjectURL(url),1000);
  }
};
