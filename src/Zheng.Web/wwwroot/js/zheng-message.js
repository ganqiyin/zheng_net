/*
 * zheng 浏览器消息 SDK（依赖同目录 signalr.min.js，@microsoft/signalr 8.0.7）
 * 用法：
 *   const client = new ZhengMessageClient({ hubUrl: location.origin + '/message-hub', accessKey: '1' });
 *   client.onStatus((status, detail) => console.log(status, detail));
 *   client.onMessage((payload, ns) => console.log(ns, payload));
 *   await client.start();
 *   await client.register('web-1');
 *   await client.subscribeTopics(['news']);
 */
(function (global) {
  class ZhengMessageClient {
    constructor(options) {
      const opts = options || {};
      const origin = global.location ? global.location.origin : '';
      this.hubUrl = opts.hubUrl || (origin + '/message-hub');
      this.accessKey = opts.accessKey === undefined ? '1' : opts.accessKey;
      this._messageHandlers = [];
      this._statusHandlers = [];
      if (!global.signalR) throw new Error('signalR 未加载，请先引入 /js/signalr.min.js');
      this.connection = new global.signalR.HubConnectionBuilder()
        .withUrl(this._buildUrl())
        .withAutomaticReconnect([0, 2000, 5000, 10000])
        .configureLogging(global.signalR.LogLevel.Warning)
        .build();
      this.connection.on('message', (payload, ns) => this._emitMessage(payload, ns));
      this.connection.onreconnecting(err => this._emitStatus('reconnecting', err && err.message));
      this.connection.onreconnected(id => this._emitStatus('connected', id));
      this.connection.onclose(err => this._emitStatus('disconnected', err && err.message));
    }

    _buildUrl() {
      if (!this.accessKey) return this.hubUrl;
      return this.hubUrl + (this.hubUrl.indexOf('?') >= 0 ? '&' : '?') +
        'accessKey=' + encodeURIComponent(this.accessKey);
    }

    get state() {
      return this.connection ? this.connection.state : 'Disconnected';
    }

    isConnected() {
      return this.connection.state === global.signalR.HubConnectionState.Connected;
    }

    onMessage(handler) {
      if (typeof handler === 'function') this._messageHandlers.push(handler);
      return this;
    }

    onStatus(handler) {
      if (typeof handler === 'function') this._statusHandlers.push(handler);
      return this;
    }

    _emitMessage(payload, ns) {
      this._messageHandlers.forEach(h => {
        try { h(payload, ns); } catch (e) { console.error(e); }
      });
    }

    _emitStatus(status, detail) {
      this._statusHandlers.forEach(h => {
        try { h(status, detail); } catch (e) { console.error(e); }
      });
    }

    async start() {
      await this.connection.start();
      this._emitStatus('connected');
      return this;
    }

    async stop() {
      await this.connection.stop();
      this._emitStatus('disconnected');
    }

    register(clientId) {
      return this.connection.invoke('Register', clientId);
    }

    subscribeTopics(topics) {
      return this.connection.invoke('SubscribeTopics', topics || []);
    }
  }

  global.ZhengMessageClient = ZhengMessageClient;
})(window);
