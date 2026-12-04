// RoadSenseGamepad.jslib
// Bridge between the browser Gamepad API (navigator.getGamepads()) and C# (WheelInput.cs).
//
// Why a custom plugin? A MOZA R3 shows up in the browser as a "non-standard" gamepad
// (gamepad.mapping === ""), so its axes/buttons are NOT in the usual Xbox layout.
// We simply copy the RAW axis and button values into C# arrays every frame and let the
// calibration screen decide which index is steering / throttle / brake.
//
// Memory note: C# passes float[] / int[] arrays. In WebGL they arrive here as pointers
// into the Unity heap, so we write into HEAPF32 / HEAP32 at (pointer >> 2) + i.

var RoadSenseGamepad = {

  // Called once from C#. Adds console logging so you can see connect/disconnect events,
  // and a helper you can call from the browser console: RoadSenseGamepad.dump()
  RSGP_Init: function () {
    if (window.RoadSenseGamepad) return;
    window.addEventListener('gamepadconnected', function (e) {
      console.log('[RoadSenseGamepad] connected #' + e.gamepad.index + ': "' + e.gamepad.id +
        '" mapping="' + e.gamepad.mapping + '" axes=' + e.gamepad.axes.length +
        ' buttons=' + e.gamepad.buttons.length);
    });
    window.addEventListener('gamepaddisconnected', function (e) {
      console.log('[RoadSenseGamepad] disconnected #' + e.gamepad.index + ': "' + e.gamepad.id + '"');
    });
    window.RoadSenseGamepad = {
      // Prints every connected pad with its live raw values.
      dump: function () {
        var pads = navigator.getGamepads ? navigator.getGamepads() : [];
        var found = 0;
        for (var i = 0; i < pads.length; i++) {
          var p = pads[i];
          if (!p) continue;
          found++;
          console.log('#' + i + ' "' + p.id + '" mapping="' + p.mapping + '"');
          console.log('  axes:', Array.prototype.map.call(p.axes, function (a) { return a.toFixed(3); }).join(' | '));
          console.log('  buttons pressed:', p.buttons.map(function (b, j) { return b.pressed ? j : null; })
            .filter(function (j) { return j !== null; }).join(', ') || '(none)');
        }
        if (!found) console.log('No gamepad yet. Press a button / turn the wheel while this tab is focused.');
      }
    };
    console.log('[RoadSenseGamepad] ready. Type RoadSenseGamepad.dump() to inspect pads.');
  },

  // Length of the browser's gamepad slot list (some slots may be null).
  RSGP_SlotCount: function () {
    if (!navigator.getGamepads) return 0;
    return navigator.getGamepads().length;
  },

  // Returns the pad's id string ("" if the slot is empty).
  // Unity frees the returned buffer automatically.
  RSGP_GetId: function (slot) {
    var pads = navigator.getGamepads ? navigator.getGamepads() : [];
    var p = pads[slot];
    var id = (p && p.connected) ? p.id : '';
    var size = lengthBytesUTF8(id) + 1;
    var buffer = _malloc(size);
    stringToUTF8(id, buffer, size);
    return buffer;
  },

  // Copies the raw state of one pad into C# arrays.
  // counts[0] = real number of axes, counts[1] = real number of buttons.
  // Returns 1 if the pad exists, 0 otherwise.
  RSGP_Read: function (slot, axesPtr, maxAxes, buttonsPtr, maxButtons, countsPtr) {
    var pads = navigator.getGamepads ? navigator.getGamepads() : [];
    var p = pads[slot];
    if (!p || !p.connected) {
      HEAP32[(countsPtr >> 2)] = 0;
      HEAP32[(countsPtr >> 2) + 1] = 0;
      return 0;
    }
    var na = Math.min(p.axes.length, maxAxes);
    for (var i = 0; i < na; i++) HEAPF32[(axesPtr >> 2) + i] = p.axes[i];
    var nb = Math.min(p.buttons.length, maxButtons);
    // button.value is 0..1 (analog for some devices); pressed is a bool.
    for (var j = 0; j < nb; j++) {
      var b = p.buttons[j];
      HEAPF32[(buttonsPtr >> 2) + j] = b.pressed ? Math.max(b.value, 1) : b.value;
    }
    HEAP32[(countsPtr >> 2)] = na;
    HEAP32[(countsPtr >> 2) + 1] = nb;
    return 1;
  }
};

mergeInto(LibraryManager.library, RoadSenseGamepad);
