var RoadSenseTrainingWebSocket = {
  $RoadSenseTrainingState: {
    socket: null,
    gameObject: null
  },
  RoadSenseTrainingConnect: function(gameObjectPtr, urlPtr, authenticationPtr) {
    var gameObject = UTF8ToString(gameObjectPtr);
    var url = UTF8ToString(urlPtr);
    var authentication = UTF8ToString(authenticationPtr);
    if (RoadSenseTrainingState.socket) {
      RoadSenseTrainingState.socket.onclose = null;
      RoadSenseTrainingState.socket.close();
    }
    RoadSenseTrainingState.gameObject = gameObject;
    var socket;
    try {
      socket = new WebSocket(url);
    } catch (error) {
      SendMessage(gameObject, 'OnWebSocketError', String(error));
      return;
    }
    RoadSenseTrainingState.socket = socket;
    socket.onopen = function() {
      socket.send(authentication);
    };
    socket.onmessage = function(event) {
      if (typeof event.data === 'string') {
        SendMessage(gameObject, 'OnWebSocketMessage', event.data);
      }
    };
    socket.onerror = function() {
      SendMessage(gameObject, 'OnWebSocketError', 'Browser WebSocket connection failed.');
    };
    socket.onclose = function() {
      SendMessage(gameObject, 'OnWebSocketClose', '');
    };
  },
  RoadSenseTrainingSend: function(jsonPtr) {
    var socket = RoadSenseTrainingState.socket;
    if (!socket || socket.readyState !== WebSocket.OPEN) {
      if (RoadSenseTrainingState.gameObject) {
        SendMessage(RoadSenseTrainingState.gameObject, 'OnWebSocketError', 'WebSocket is not connected.');
      }
      return;
    }
    socket.send(UTF8ToString(jsonPtr));
  },
  RoadSenseTrainingClose: function() {
    var socket = RoadSenseTrainingState.socket;
    RoadSenseTrainingState.socket = null;
    if (socket) {
      socket.onclose = null;
      socket.onmessage = null;
      socket.onerror = null;
      socket.close();
    }
  }
};
autoAddDeps(RoadSenseTrainingWebSocket, '$RoadSenseTrainingState');
mergeInto(LibraryManager.library, RoadSenseTrainingWebSocket);
