'use strict';

// Alpha addon loader for an installed copy of the game.
var MOD_PATH = '/data/local/tmp/zs_mod_cs.dll';
var LOG_PATH = '/data/local/tmp/zs_alpha.log';
var LOGS = [];
function L(m) {
  var line = String(m);
  LOGS.push(line);
  try { console.log(line); } catch (e) { }
  try { File.writeAllText(LOG_PATH, LOGS.join('\n') + '\n'); } catch (e) { }
}

function getMod(n) { try { return Process.getModuleByName(n); } catch (e) { return null; } }
function getExp(m, n) { try { return m.getExportByName(n); } catch (e) { return null; } }

// ---------------- ZhongShengMod 加载 ----------------
var modState = 0;   // 0=等待 1=钩子就绪 2=已调用 3=失败
var FN = null;
var DOMAIN = null;

var NEED = ['mono_domain_get', 'mono_domain_assembly_open', 'mono_assembly_get_image',
  'mono_class_from_name', 'mono_class_get_method_from_name', 'mono_compile_method',
  'mono_runtime_invoke', 'mono_thread_attach', 'mono_domain_assembly_foreach', 'mono_image_get_name'];

function invokeFurniture() {
  var path = '/data/local/tmp/zs_furniture_cs.dll';
  try {
    var file;
    try { file = new File(path, 'rb'); } catch (_) { return; }
    file.close();
    var assembly = new NativeFunction(FN['mono_domain_assembly_open'], 'pointer', ['pointer', 'pointer'])(
      DOMAIN, Memory.allocUtf8String(path));
    if (assembly.isNull()) throw new Error('无法打开家具程序集');
    var image = new NativeFunction(FN['mono_assembly_get_image'], 'pointer', ['pointer'])(assembly);
    var type = new NativeFunction(FN['mono_class_from_name'], 'pointer', ['pointer', 'pointer', 'pointer'])(
      image, Memory.allocUtf8String('ZhongShengFurniture'), Memory.allocUtf8String('Loader'));
    if (type.isNull()) throw new Error('家具 Loader 类不存在');
    var init = new NativeFunction(FN['mono_class_get_method_from_name'], 'pointer', ['pointer', 'pointer', 'int'])(
      type, Memory.allocUtf8String('Init'), 0);
    if (init.isNull()) throw new Error('家具 Loader.Init 不存在');
    var exception = Memory.alloc(Process.pointerSize);
    exception.writePointer(ptr(0));
    new NativeFunction(FN['mono_runtime_invoke'], 'pointer', ['pointer', 'pointer', 'pointer', 'pointer'])(
      init, ptr(0), ptr(0), exception);
    if (!exception.readPointer().isNull()) throw new Error('家具初始化抛出托管异常');
    L('[furniture] ZhongShengFurniture.Loader.Init ok');
  } catch (e) {
    L('[furniture] ' + e);
  }
}

function invokeWorldEvents() {
  var path = '/data/local/tmp/zs_world_events.dll';
  try {
    var file;
    try { file = new File(path, 'rb'); } catch (_) { return; }
    file.close();
    var assembly = new NativeFunction(FN['mono_domain_assembly_open'], 'pointer', ['pointer', 'pointer'])(
      DOMAIN, Memory.allocUtf8String(path));
    if (assembly.isNull()) throw new Error('无法打开世界事件程序集');
    var image = new NativeFunction(FN['mono_assembly_get_image'], 'pointer', ['pointer'])(assembly);
    var type = new NativeFunction(FN['mono_class_from_name'], 'pointer', ['pointer', 'pointer', 'pointer'])(
      image, Memory.allocUtf8String('ZhongShengWorldEvents'), Memory.allocUtf8String('Loader'));
    if (type.isNull()) throw new Error('世界事件 Loader 类不存在');
    var init = new NativeFunction(FN['mono_class_get_method_from_name'], 'pointer', ['pointer', 'pointer', 'int'])(
      type, Memory.allocUtf8String('Init'), 0);
    if (init.isNull()) throw new Error('世界事件 Loader.Init 不存在');
    var exception = Memory.alloc(Process.pointerSize);
    exception.writePointer(ptr(0));
    new NativeFunction(FN['mono_runtime_invoke'], 'pointer', ['pointer', 'pointer', 'pointer', 'pointer'])(
      init, ptr(0), ptr(0), exception);
    if (!exception.readPointer().isNull()) throw new Error('世界事件初始化抛出托管异常');
    L('[world-events] ZhongShengWorldEvents.Loader.Init ok');
  } catch (e) {
    L('[world-events] ' + e);
  }
}

function invokeMod(gameImage) {
  try {
    var asm = new NativeFunction(FN['mono_domain_assembly_open'], 'pointer', ['pointer', 'pointer'])(
      DOMAIN, Memory.allocUtf8String(MOD_PATH));
    if (asm.isNull()) { L('[!] mod 加载失败 ' + MOD_PATH); return; }
    var img = new NativeFunction(FN['mono_assembly_get_image'], 'pointer', ['pointer'])(asm);
    var klass = new NativeFunction(FN['mono_class_from_name'], 'pointer', ['pointer', 'pointer', 'pointer'])(
      img, Memory.allocUtf8String('ZhongShengMod'), Memory.allocUtf8String('Loader'));
    if (klass.isNull()) { L('[!] 找不到 ZhongShengMod.Loader'); return; }
    var meth = new NativeFunction(FN['mono_class_get_method_from_name'], 'pointer', ['pointer', 'pointer', 'int'])(
      klass, Memory.allocUtf8String('Init'), 0);
    if (meth.isNull()) { L('[!] 找不到 Loader.Init'); return; }
    var exc = Memory.alloc(Process.pointerSize);
    exc.writePointer(ptr(0));
    var ret = new NativeFunction(FN['mono_runtime_invoke'], 'pointer', ['pointer', 'pointer', 'pointer', 'pointer'])(
      meth, ptr(0), ptr(0), exc);
    if (!exc.readPointer().isNull()) L('[!] Init 抛异常: ' + exc.readPointer());
    else {
      L('[ok] ZhongShengMod.Loader.Init() 执行完毕 ret=' + ret);
      installNpcChatHook(gameImage, klass);
      installGiftHook(gameImage, klass);
      installSocialLeisureHooks(gameImage, klass);
    }
  } catch (e) {
    L('[!] invokeMod 异常: ' + e);
  }
}

function installGiftHook(gameImage, loaderClass) {
  try {
    var mono = getMod('libmonobdwgc-2.0.so');
    var unbox = new NativeFunction(mono.getExportByName('mono_object_unbox'), 'pointer', ['pointer']);
    var findClass = new NativeFunction(FN['mono_class_from_name'], 'pointer', ['pointer', 'pointer', 'pointer']);
    var findMethod = new NativeFunction(FN['mono_class_get_method_from_name'], 'pointer', ['pointer', 'pointer', 'int']);
    var name = function (value) { return Memory.allocUtf8String(value); };
    var giftClass = findClass(gameImage, name('Role.Action'), name('Action_Give'));
    var bridge = findMethod(loaderClass, name('TryHandleNativeGift'), 3);
    if (giftClass.isNull() || bridge.isNull()) throw new Error('赠礼入口未找到');
    var method = findMethod(giftClass, name('_onGiveItem'), 2);
    if (method.isNull()) throw new Error('赠礼回调未找到');
    var body = new NativeFunction(FN['mono_compile_method'], 'pointer', ['pointer'])(method);
    if (body.isNull()) throw new Error('赠礼回调地址不可用');
    var original = new NativeFunction(body, 'void', ['pointer', 'pointer', 'pointer']);
    var invoke = new NativeFunction(FN['mono_runtime_invoke'], 'pointer', ['pointer', 'pointer', 'pointer', 'pointer']);
    var unityThread = Process.getCurrentThreadId();
    Interceptor.replace(body, new NativeCallback(function (action, item, sender) {
      if (Process.getCurrentThreadId() !== unityThread || action.isNull() || sender.isNull()) {
        original(action, item, sender);
        return;
      }
      var args = Memory.alloc(Process.pointerSize * 4), exception = args.add(Process.pointerSize * 3);
      args.writePointer(action);
      args.add(Process.pointerSize).writePointer(item);
      args.add(Process.pointerSize * 2).writePointer(sender);
      exception.writePointer(ptr(0));
      var result = invoke(bridge, ptr(0), args, exception);
      if (exception.readPointer().isNull() && !result.isNull()) {
        if (unbox(result).readU8() === 0) original(action, item, sender);
      } else L('[gift] 结算异常，保留本次转移结果供核对');
    }, 'void', ['pointer', 'pointer', 'pointer']));
    L('[gift] Action_Give._onGiveItem installed');
  } catch (e) { L('[gift] 加载失败，保留原版赠礼 ' + e); }
}

function installSocialLeisureHooks(gameImage, loaderClass) {
  try {
    var mono = getMod('libmonobdwgc-2.0.so');
    var nf = function (name, ret, args) { return new NativeFunction(mono.getExportByName(name), ret, args); };
    var name = function (value) { return Memory.allocUtf8String(value); };
    var findClass = nf('mono_class_from_name', 'pointer', ['pointer', 'pointer', 'pointer']);
    var findMethod = nf('mono_class_get_method_from_name', 'pointer', ['pointer', 'pointer', 'int']);
    var npcClass = findClass(gameImage, name(''), name('Npc'));
    var guard = findMethod(loaderClass, name('HoldSocialLeisure'), 1);
    var active = nf('mono_class_get_field_from_name', 'pointer', ['pointer', 'pointer'])(loaderClass, name('SocialLeaseCount'));
    var vtable = nf('mono_class_vtable', 'pointer', ['pointer', 'pointer'])(DOMAIN, loaderClass);
    if (npcClass.isNull() || guard.isNull() || active.isNull() || vtable.isNull()) {
      L('[schedule] 社交仲裁入口未找到');
      return;
    }
    var read = nf('mono_field_static_get_value', 'void', ['pointer', 'pointer', 'pointer']);
    var compile = nf('mono_compile_method', 'pointer', ['pointer']);
    var invoke = nf('mono_runtime_invoke', 'pointer', ['pointer', 'pointer', 'pointer', 'pointer']);
    var unbox = nf('mono_object_unbox', 'pointer', ['pointer']);
    var unityThread = Process.getCurrentThreadId();
    var enabled = true;
    var slot = Memory.alloc(Process.pointerSize * 2);
    var exc = slot.add(Process.pointerSize);
    function held(npc) {
      if (!enabled || Process.getCurrentThreadId() !== unityThread || npc.isNull()) return false;
      try {
        read(vtable, active, slot);
        if (slot.readS32() === 0) return false;
        slot.writePointer(npc);
        exc.writePointer(ptr(0));
        var result = invoke(guard, ptr(0), slot, exc);
        if (!exc.readPointer().isNull() || result.isNull()) throw new Error('社交状态判定失败');
        return unbox(result).readU8() !== 0;
      } catch (e) {
        enabled = false;
        L('[schedule] 已恢复原生空闲调度 ' + e);
        return false;
      }
    }
    function entry(methodName) {
      var method = findMethod(npcClass, name(methodName), 1);
      if (method.isNull()) throw new Error(methodName + ' 未找到');
      var body = compile(method);
      if (body.isNull()) throw new Error(methodName + ' JIT 地址不可用');
      return body;
    }
    var leisure = entry('tryToDoRamdomAction'), leave = entry('_leaveCurrentScene');
    var originalLeisure = new NativeFunction(leisure, 'uint8', ['pointer', 'uint8']);
    var originalLeave = new NativeFunction(leave, 'void', ['pointer', 'pointer']);
    Interceptor.replace(leisure, new NativeCallback(function (npc, items) {
      return held(npc) ? 1 : originalLeisure(npc, items);
    }, 'uint8', ['pointer', 'uint8']));
    Interceptor.replace(leave, new NativeCallback(function (npc, nextScene) {
      if (!held(npc)) originalLeave(npc, nextScene);
    }, 'void', ['pointer', 'pointer']));
    L('[schedule] NPC leisure and scene guard installed');
  } catch (e) { L('[schedule] 空闲仲裁挂载失败 ' + e); }
}

function installNpcChatHook(gameImage, loaderClass) {
  try {
    var mono = getMod('libmonobdwgc-2.0.so');
    var unboxExport = mono && getExp(mono, 'mono_object_unbox');
    if (!unboxExport) { L('[dialogue] Mono 解包接口不可用'); return; }
    var findMethod = new NativeFunction(FN['mono_class_get_method_from_name'], 'pointer', ['pointer', 'pointer', 'int']);
    var bridge = findMethod(loaderClass, Memory.allocUtf8String('TryHandleNativeChat'), 2);
    var menuClass = new NativeFunction(FN['mono_class_from_name'], 'pointer', ['pointer', 'pointer', 'pointer'])(
      gameImage, Memory.allocUtf8String(''), Memory.allocUtf8String('GameUI_BaseAction_Main'));
    if (bridge.isNull() || menuClass.isNull()) { L('[dialogue] 找不到托管入口或动作菜单'); return; }
    var onClick = findMethod(menuClass, Memory.allocUtf8String('OnOpClick'), 1);
    if (onClick.isNull()) { L('[dialogue] 找不到原生动作按钮回调'); return; }
    var address = new NativeFunction(FN['mono_compile_method'], 'pointer', ['pointer'])(onClick);
    if (address.isNull()) { L('[dialogue] 原生动作按钮 JIT 地址不可用'); return; }

    var original = new NativeFunction(address, 'void', ['pointer', 'pointer']);
    var invoke = new NativeFunction(FN['mono_runtime_invoke'], 'pointer', ['pointer', 'pointer', 'pointer', 'pointer']);
    var unbox = new NativeFunction(unboxExport, 'pointer', ['pointer']);
    var unityThread = Process.getCurrentThreadId();
    var enabled = true;
    Interceptor.replace(address, new NativeCallback(function (menu, action) {
      if (enabled && Process.getCurrentThreadId() === unityThread && !menu.isNull() && !action.isNull()) {
        try {
          var args = Memory.alloc(Process.pointerSize * 3);
          var exception = args.add(Process.pointerSize * 2);
          args.writePointer(menu);
          args.add(Process.pointerSize).writePointer(action);
          exception.writePointer(ptr(0));
          var result = invoke(bridge, ptr(0), args, exception);
          if (!exception.readPointer().isNull() || result.isNull()) throw new Error('托管对话入口失败');
          if (unbox(result).readU8() !== 0) return;
        } catch (e) {
          enabled = false;
          L('[dialogue] 已回退原版菜单 ' + e);
        }
      }
      original(menu, action);
    }, 'void', ['pointer', 'pointer']));
    L('[dialogue] GameUI_BaseAction_Main.OnOpClick (Npc Action_Chat) Hook installed @ ' + address + ' thread=' + unityThread);
  } catch (e) {
    L('[dialogue] 挂载失败，保留原版菜单 ' + e);
  }
}

var probe = 0;

function getDomain() {
  if (DOMAIN && !DOMAIN.isNull()) return DOMAIN;
  var m = getMod('libmonobdwgc-2.0.so');
  if (!m) return null;
  try {
    var f1 = getExp(m, 'mono_domain_get');
    if (f1) {
      var d = new NativeFunction(f1, 'pointer', [])();
      if (!d.isNull()) { DOMAIN = d; return DOMAIN; }
    }
  } catch (e) { L('[!] domain_get 异常 ' + e); }
  try {
    var f2 = getExp(m, 'mono_get_root_domain');
    if (f2) {
      var d2 = new NativeFunction(f2, 'pointer', [])();
      if (!d2.isNull()) { L('[mod] 用 root domain ' + d2); DOMAIN = d2; return DOMAIN; }
    }
  } catch (e) { L('[!] root_domain 异常 ' + e); }
  return null;
}

function findImage(name) {
  var found = null;
  try {
    var cb = new NativeCallback(function (asm, user) {
      if (found) return;
      try {
        var img = new NativeFunction(FN['mono_assembly_get_image'], 'pointer', ['pointer'])(asm);
        if (img.isNull()) return;
        var nm = new NativeFunction(FN['mono_image_get_name'], 'pointer', ['pointer'])(img);
        if (nm.isNull()) return;
        if (nm.readUtf8String() === name) found = img;
      } catch (e) { }
    }, 'void', ['pointer', 'pointer']);
    new NativeFunction(FN['mono_domain_assembly_foreach'], 'void', ['pointer', 'pointer', 'pointer'])(
      DOMAIN, cb, ptr(0));
  } catch (e) { L('[!] foreach 异常 ' + e); }
  return found;
}

function tryMod() {
  if (modState !== 0) return;
  probe++;
  var m = getMod('libmonobdwgc-2.0.so');
  if (!m) return;
  if (!FN) {
    FN = {};
    for (var i = 0; i < NEED.length; i++) {
      var e = getExp(m, NEED[i]);
      if (!e) { L('[!] mono 导出缺失: ' + NEED[i]); modState = 3; return; }
      FN[NEED[i]] = e;
    }
  }
  var dm = getDomain();
  if (!dm) { if (probe === 1 || probe % 20 === 0) L('[mod] domain 未就绪 #' + probe); return; }
  try {
    new NativeFunction(FN['mono_thread_attach'], 'pointer', ['pointer'])(dm);
  } catch (e) { L('[!] thread_attach 异常 ' + e); }

  var img = findImage('Assembly-CSharp');
  if (!img) { if (probe === 1 || probe % 20 === 0) L('[mod] 等待 Assembly-CSharp #' + probe); return; }
  if (probe <= 2) L('[mod] 使用 image @ ' + img + ' #' + probe);
  var klass = new NativeFunction(FN['mono_class_from_name'], 'pointer', ['pointer', 'pointer', 'pointer'])(
    img, Memory.allocUtf8String(''), Memory.allocUtf8String('GameWorldManager'));
  if (klass.isNull()) { L('[!] 找不到 GameWorldManager'); modState = 3; return; }
  var meth = null;
  var pcs = [1, -1];
  for (var pi = 0; pi < pcs.length && !meth; pi++) {
    var m2 = new NativeFunction(FN['mono_class_get_method_from_name'], 'pointer', ['pointer', 'pointer', 'int'])(
      klass, Memory.allocUtf8String('onGameTimeUpdate'), pcs[pi]);
    if (!m2.isNull()) { meth = m2; L('[mod] onGameTimeUpdate 命中 paramCount=' + pcs[pi]); }
  }
  if (!meth) {
    var names = [];
    try {
      var mm = getMod('libmonobdwgc-2.0.so');
      var fList = getExp(mm, 'mono_class_get_methods');
      var fName = getExp(mm, 'mono_method_get_name');
      if (fList && fName) {
        var iter = Memory.alloc(Process.pointerSize);
        iter.writePointer(ptr(0));
        for (var k = 0; k < 300; k++) {
          var mo = new NativeFunction(fList, 'pointer', ['pointer', 'pointer'])(klass, iter);
          if (mo.isNull()) break;
          var nmn = new NativeFunction(fName, 'pointer', ['pointer'])(mo);
          if (!nmn.isNull()) names.push(nmn.readUtf8String());
        }
      } else { L('[!] 缺 mono_class_get_methods/mono_method_get_name'); }
    } catch (e) { L('[!] 列方法异常 ' + e); }
    L('[mod] methods(' + names.length + ')=' + names.slice(0, 40).join(','));
    L('[!] 找不到 onGameTimeUpdate');
    modState = 3;
    return;
  }
  var addr = new NativeFunction(FN['mono_compile_method'], 'pointer', ['pointer'])(meth);
  if (addr.isNull()) { L('[!] mono_compile_method 失败'); modState = 3; return; }

  L('[mod] 主线程钩子就绪 @ ' + addr);
  modState = 1;
  Interceptor.attach(addr, {
    onEnter: function () {
      if (modState !== 1) return;
      modState = 2;
      try { new NativeFunction(FN['mono_thread_attach'], 'pointer', ['pointer'])(DOMAIN); } catch (e) { }
      invokeMod(img);
      invokeFurniture();
      invokeWorldEvents();
    }
  });
}

// ---------------- 启动 ----------------
L('[boot] ZhongShengMod Alpha pid=' + Process.id);
var attempts = 0;
var loaderPoll = setInterval(function () {
  tryMod();
  // After installation the game-time hook stays armed while the title screen waits.
  if (modState !== 0 || ++attempts >= 240) clearInterval(loaderPoll);
}, 500);

(function bypassDynamicFpsSleep() {
  if (Process.arch !== 'arm') return;

  const addressMask = ptr('0xfffffffe');
  const dynamicFpsSymbol = '_ZN7android13MiSurfaceImpl12doDynamicFpsEv';
  const sleepForSymbol = '_ZNSt3__111this_thread9sleep_forERKNS_6chrono8durationIxNS_5ratioILx1ELx1000000000EEEEE';
  const tag = '[MIUI FPS] ';
  let observed = false;

  function armMiuiSleep(module) {
    if (observed || module.path !== '/system_ext/lib/libmigui.so') return;
    observed = true;
    let marker = null;
    try {
      const entry = module.getExportByName(dynamicFpsSymbol).and(addressMask);
      const nativeCall = module.base.add(0x7a42);
      if (!entry.equals(module.base.add(0x76e4)) || nativeCall.readU32() !== 0xe8bef006)
        throw new Error('doDynamicFps call site differs');

      // The process can map libc++ more than once. Use this import's actual
      // target instead of selecting another copy of libc++ by name.
      const sleepFor = module.base.add(0xf6dc).readPointer();
      const cpp = Process.getModuleByAddress(sleepFor.and(addressMask));
      const bionicCall = cpp.base.add(0x77c66);
      if (cpp.path !== '/system/lib/libc++.so' || !sleepFor.equals(cpp.getExportByName(sleepForSymbol)) ||
          !sleepFor.and(addressMask).equals(cpp.base.add(0x77c10)) || bionicCall.readU32() !== 0xec94f03c)
        throw new Error('sleep_for call site differs');

      const nanosleep = cpp.base.add(0xb99e0).readPointer();
      if (!nanosleep.equals(Process.getModuleByName('libc.so').getExportByName('nanosleep')))
        throw new Error('sleep_for does not resolve to the verified nanosleep');

      const miuiReturn = nativeCall.add(4);
      const sleepReturn = bionicCall.add(4);
      const zero = Memory.alloc(8);
      zero.writeU32(0);
      zero.add(4).writeU32(0);
      const active = new Set();
      let count = 0;
      let requestedNs = 0;
      let lastTid = 0;

      marker = Interceptor.attach(sleepFor, {
        onEnter() {
          if (!this.returnAddress.and(addressMask).equals(miuiReturn)) return;
          this.fromDynamicFps = true;
          active.add(this.threadId);
        },
        onLeave() {
          if (this.fromDynamicFps) active.delete(this.threadId);
        }
      });

      Interceptor.attach(nanosleep, {
        onEnter(args) {
          if (!active.has(this.threadId) || !this.returnAddress.and(addressMask).equals(sleepReturn)) return;
          const duration = args[0];
          const nanoseconds = duration.add(4).readS32();
          if (duration.readS32() !== 0 || nanoseconds <= 0 || nanoseconds >= 1000000000) return;
          args[0] = zero;
          count++;
          requestedNs += nanoseconds;
          lastTid = this.threadId;
        }
      });

      L(tag + 'armed doDynamicFps -> sleep_for -> nanosleep');
      let batches = 0;
      let lastCount = 0;
      let lastNs = 0;
      const report = setInterval(() => {
        if (count === lastCount) return;
        L(tag + 'zeroed=' + (count - lastCount) + ' total=' + count +
          ' meanRequestedMs=' + ((requestedNs - lastNs) / (count - lastCount) / 1e6).toFixed(2) +
          ' tid=' + lastTid);
        lastCount = count;
        lastNs = requestedNs;
        if (++batches === 5) clearInterval(report);
      }, 2000);
    } catch (error) {
      if (marker !== null) marker.detach();
      L(tag + 'disabled: ' + error.message);
    }
  }

  Process.attachModuleObserver({ onAdded: armMiuiSleep });
})();
