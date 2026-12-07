"""Real isolated HTTP service: discover Codex installed after launch; no executable/model calls."""
import json,os,subprocess,sys,time,urllib.request,uuid
from pathlib import Path
root=Path(__file__).resolve().parents[1]
out=root/'artifacts/readiness-0231'/uuid.uuid4().hex;out.mkdir(parents=True)
home=out/'home';home.mkdir()
fake=home/'late-codex.exe'
env=dict(os.environ,SCENEFLOW_POST_TOKEN='readiness-fixture-token',USERPROFILE=str(home),HOME=str(home),PATH='',RHINOSCENEFLOW_CODEX=str(fake))
command=[sys.executable,'-I','-X','utf8',str(root/'src/RhinoSceneFlow.Plugin/PostProduction/server.py'),'--data',str(out/'service')]
server=subprocess.Popen(command,env=env,stdout=subprocess.DEVNULL,stderr=(out/'server.log').open('w',encoding='utf8'))
try:
    config=out/'service/server.json'
    # Server discovery file uses the existing service.json contract.
    config=out/'service/service.json'
    deadline=time.monotonic()+25
    while not config.exists():
        if server.poll() is not None:raise RuntimeError('Fixture service exited; see '+str(out/'server.log'))
        if time.monotonic()>deadline:raise TimeoutError('Fixture service did not start')
        time.sleep(.1)
    settings=json.loads(config.read_text());base='http://127.0.0.1:'+str(settings['port'])
    def call(route,post=False):
        req=urllib.request.Request(base+route,data=b'{}' if post else None,headers={'Authorization':'Bearer readiness-fixture-token','Content-Type':'application/json'})
        return json.load(urllib.request.urlopen(req,timeout=10))
    installed_fallback=call('/api/status')['codexAvailable']
    fake.write_bytes(b'not an executable; must never run')
    if os.name!='nt':assert call('/api/status')['codexAvailable']==installed_fallback
    fake.chmod(0o700)
    assert call('/api/status')['codexAvailable']
    with subprocess.Popen(command,env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL) as duplicate:
        try:assert duplicate.wait(timeout=10)==0
        finally:
            if duplicate.poll() is None:duplicate.terminate()
    assert json.loads(config.read_text())==settings
    fake.unlink()
    assert call('/api/status')['codexAvailable']==installed_fallback
    call('/api/shutdown',True);server.wait(timeout=10)
    print(json.dumps(dict(realHttp=True,lateInstallDetected=not installed_fallback,removedExecutableDetected=not installed_fallback,duplicateStartupPrevented=True,modelCalls=0,folder=str(out))))
finally:
    if server.poll() is None:server.terminate();server.wait(timeout=10)
