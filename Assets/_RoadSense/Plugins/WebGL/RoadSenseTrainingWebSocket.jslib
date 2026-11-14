// Browser bridge: instead of a WebSocket backend, Unity talks to functions defined in
// play/bridge.js (window.roadSenseCheckLogin / window.roadSenseSaveResult).
// The C# side (TrainingResultReporter) does not need to change its protocol.
var RoadSenseTrainingWebSocket = {
  $RoadSenseTrainingState: {
    gameObject: null
  },

  // Called by Connect(): checks that someone is signed in on the website.
  RoadSenseTrainingConnect: function(gameObjectPtr, urlPtr, authenticationPtr) {
    var gameObject = UTF8ToString(gameObjectPtr);
    RoadSenseTrainingState.gameObject = gameObject;
    var check = window.roadSenseCheckLogin;
    if (typeof check !== 'function') {
      SendMessage(gameObject, 'OnWebSocketError', 'Website bridge (bridge.js) is not loaded.');
      return;
    }
    check().then(function(signedIn) {
      if (signedIn) {
        SendMessage(gameObject, 'OnWebSocketMessage', JSON.stringify({ type: 'authenticated' }));
      } else {
        SendMessage(gameObject, 'OnWebSocketMessage', JSON.stringify({ type: 'error', message: 'Sign in on the RoadSense website first.' }));
      }
    }).catch(function(error) {
      SendMessage(gameObject, 'OnWebSocketError', String(error));
    });
  },

  // Called for every finished scenario: saves the result to Firestore through the page.
  RoadSenseTrainingSend: function(jsonPtr) {
    var json = UTF8ToString(jsonPtr);
    var gameObject = RoadSenseTrainingState.gameObject;
    var save = window.roadSenseSaveResult;
    if (typeof save !== 'function') {
      if (gameObject) SendMessage(gameObject, 'OnWebSocketError', 'Website bridge (bridge.js) is not loaded.');
      return;
    }
    save(json).then(function(reply) {
      SendMessage(gameObject, 'OnWebSocketMessage', JSON.stringify(reply));
    }).catch(function(error) {
      SendMessage(gameObject, 'OnWebSocketError', String(error && error.message ? error.message : error));
    });
  },

  RoadSenseTrainingClose: function() {
    // Nothing to close: there is no socket any more.
  }
};
autoAddDeps(RoadSenseTrainingWebSocket, '$RoadSenseTrainingState');
mergeInto(LibraryManager.library, RoadSenseTrainingWebSocket);
