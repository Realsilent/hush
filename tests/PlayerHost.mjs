// Exercise the embedded page offline. No account, network or SDK distribution.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import vm from 'node:vm';
const html=readFileSync(new URL('../desktop/PlayerHost.html', import.meta.url),'utf8');
const code=html.match(/<script>([\s\S]*?)<\/script>/)[1].replace('__LEVEL__','33');
const messages=[];
const listeners=new Map();
const webview={postMessage:m=>messages.push(m),addEventListener(){}};
const window={chrome:{webview},addEventListener(){}};
class Player {
    constructor(config){assert.equal(config.volume,.33);}
    addListener(name,fn){listeners.set(name,fn);}
    async connect(){return true;}
}
vm.runInNewContext(code,{window,Spotify:{Player}});
await window.onSpotifyWebPlaybackSDKReady();
const state=listeners.get('player_state_changed');
const play=(uri,paused=false)=>state({paused,track_window:{current_track:{uri}}});
state(null);
play('one');play('one');play('one',true);play('one');
state(null);play('two');play('two');play('three',true);play('three');
assert.deepEqual(messages,['playing','paused','playing','track','track','paused','playing']);
console.log('PASS one notification per Spotify track change. No title, URI or credential sent.');
