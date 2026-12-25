// ブラウザ版だけの機能。Esc でマウスが外れても Unity の Cursor.lockState は変わらないので、ブラウザに直接聞く。
mergeInto(LibraryManager.library, {
  PA_IsPointerLocked: function () { return document.pointerLockElement ? 1 : 0; }
});
