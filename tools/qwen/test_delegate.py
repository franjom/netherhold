import importlib.util
import pathlib
import io
import json
import tempfile
import os
import shutil
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
import urllib.error
import unittest
from unittest.mock import patch

SPEC = importlib.util.spec_from_file_location('delegate', pathlib.Path(__file__).with_name('delegate.py'))
d = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(d)


class Contracts(unittest.TestCase):
    def setUp(self):
        self.fixture = tempfile.TemporaryDirectory(prefix='qwen-contract-')
        self.addCleanup(self.fixture.cleanup)
        self.root = pathlib.Path(self.fixture.name).resolve()
        self.root_patch = patch.object(d, 'ROOT', self.root)
        self.root_patch.start()
        self.addCleanup(self.root_patch.stop)
        self.env = patch.dict(d.os.environ, {'QWEN_API_BASE_URL': 'http://example.test/v1', 'QWEN_API_KEY': 'secret', 'QWEN_MODEL_ID': 'actual-id'})
        self.env.start()
        self.addCleanup(self.env.stop)
        self.mcp_env = patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '', 'QWEN_MCP_GHIDRA': '', 'QWEN_MCP_CONCORD': '0'})
        self.mcp_env.start()
        self.addCleanup(self.mcp_env.stop)

    def test_watchdog_counts_lookups_and_only_source_changes_reset_it(self):
        workflow = d.load_workflow()
        guard = workflow.Watchdog(0)
        rows = [(str(i), 'read', 'completed', i, i, i) for i in range(40)]
        self.assertEqual(guard.observe(rows, {}, 1), 'warning')
        self.assertIsNone(guard.observe(rows, {}, 2))
        rows += [(str(i), 'grep', 'completed', i, i, i) for i in range(40, 50)]
        self.assertTrue(guard.observe(rows, {}, 3).startswith('blocked:'))
        self.assertIsNone(guard.observe(rows, {'src/file.cs': 'new'}, 4))
        self.assertTrue(guard.observe(rows, {'src/file.cs': 'new'}, 605).startswith('blocked:'))
        native_guard = workflow.Watchdog(0)
        native_rows = [(str(i),'memory_search_nodes','completed',i,i,i) for i in range(40)]
        self.assertEqual(native_guard.observe(native_rows,{},1),'warning')

    def test_watchdog_reads_only_tool_metadata(self):
        import sqlite3
        from contextlib import closing
        database = self.root/'runtime.db'
        with closing(sqlite3.connect(database)) as connection, connection:
            connection.execute('create table session_part(message_id, ordinal, session_id, type, time_updated, data)')
            connection.execute('insert into session_part values(?,?,?,?,?,?)',
                ('m', 0, 'session', 'reasoning', 1, 'not even valid JSON: must never be selected'))
            connection.execute('insert into session_part values(?,?,?,?,?,?)',
                ('m', 1, 'session', 'tool', 4, json.dumps({'name':'read','state':{'status':'completed'},'time':{'created':1,'completed':4}})))
        rows = d.load_workflow().tool_metadata(database, 'session')
        self.assertEqual(len(rows), 1)
        self.assertEqual(rows[0][1], 'read')
    def test_stream_activity_extends_silence_without_resetting_lookup_budget(self):
        workflow = d.load_workflow()
        guard = workflow.Watchdog(0)
        rows = [(str(i), 'read', 'completed', i, i, i) for i in range(40)]
        self.assertEqual(guard.observe(rows, {}, 1, 1), 'warning')
        self.assertIsNone(guard.observe(rows, {}, 602, 2))
        self.assertEqual(guard.reads, 40)
        rows += [(str(i), 'grep', 'completed', i, i, i) for i in range(40, 50)]
        self.assertIn('fifty', guard.observe(rows, {}, 603, 3))
    def test_stream_heartbeat_must_advance_and_cannot_extend_generation_forever(self):
        workflow = d.load_workflow()
        guard = workflow.Watchdog(0)
        self.assertIsNone(guard.observe([], {}, 0, 1))
        self.assertIn('ten minutes', guard.observe([], {}, 601, 1))
        for replay in [0, -1, True]:
            guard = workflow.Watchdog(0)
            guard.observe([], {}, 0, 1)
            self.assertIn('ten minutes', guard.observe([], {}, 601, replay))
        guard = workflow.Watchdog(0)
        for index, now in enumerate([0, 599, 1198, 1799], 1):
            self.assertIsNone(guard.observe([], {}, now, index))
        self.assertIn('thirty minutes', guard.observe([], {}, 1800, 5))
    def test_new_tool_or_source_progress_resets_stream_only_backstop(self):
        workflow = d.load_workflow()
        for source_change in [False, True]:
            guard = workflow.Watchdog(0)
            guard.observe([], {}, 0, 1)
            guard.observe([], {}, 599, 2)
            guard.observe([], {}, 1198, 3)
            rows = [] if source_change else [('new', 'read', 'completed', 1, 1, 1)]
            fingerprint = {'src/file.cs': 'new'} if source_change else {}
            self.assertIsNone(guard.observe(rows, fingerprint, 1799, 4))
            self.assertIsNone(guard.observe(rows, fingerprint, 2300, 5))
            self.assertIsNone(guard.observe(rows, fingerprint, 2800, 6))
            self.assertIsNone(guard.observe(rows, fingerprint, 3300, 7))
            self.assertIn('thirty minutes', guard.observe(rows, fingerprint, 3599, 8))
    def test_heartbeat_scope_rejects_stale_resume_wrong_session_and_malformed_files(self):
        workflow = d.load_workflow()
        control = self.root/'current-generation'
        control.mkdir()
        valid = dict(schema=1, generation=control.name, session_id='session', sequence=4,
                     kind='session.reasoning.delta', observed_at=123)
        path = control/'activity.json'
        self.assertIsNone(workflow.activity_sequence(control, 'session'))
        for value in [[], None, dict(valid, generation='earlier-resume'), dict(valid, session_id='other'),
                      dict(valid, sequence=True), dict(valid, sequence=0), dict(valid, kind='server.ping'),
                      dict(valid, observed_at='now'), dict(valid, observed_at=True),
                      dict(valid, observed_at=float('nan')), dict(valid, observed_at=float('inf')),
                      dict(valid, delta='payload-must-not-be-in-metadata')]:
            path.write_text(json.dumps(value))
            self.assertIsNone(workflow.activity_sequence(control, 'session'))
        path.write_text('{bad json')
        self.assertIsNone(workflow.activity_sequence(control, 'session'))
        path.write_text(json.dumps(valid))
        self.assertEqual(workflow.activity_sequence(control, 'session'), 4)
    def test_event_metadata_recorder_never_accesses_or_logs_private_payload(self):
        module = pathlib.Path(d.__file__).with_name('stream_progress.mjs').as_uri()
        script = '''
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {join} from 'node:path';
import {ProgressRecorder,EventFrames} from __MODULE__;
let now=0;
const recorder=new ProgressRecorder(process.argv[1],'current',()=>now);
const payload={sessionID:'current',assistantMessageID:'msg_assistant',ordinal:0,get delta(){throw new Error('private payload accessed');}};
assert.equal(recorder.accept({id:'ignored',type:'server.ping',data:payload}),false);
assert.equal(recorder.accept({id:'wrong-session',type:'session.reasoning.delta',data:{sessionID:'other',assistantMessageID:'assistant',ordinal:0}}),false);
for(const bad of [
 {type:'session.reasoning.delta',data:{sessionID:'current'}},
 {id:'',type:'session.reasoning.delta',data:payload},
 {id:'bad',type:'session.reasoning.delta',data:{sessionID:'current',assistantMessageID:'assistant',ordinal:-1}},
 {id:'bad',type:'session.reasoning.delta',data:{sessionID:'current',assistantMessageID:'assistant',ordinal:'0'}},
]) assert.equal(recorder.accept(bad),false);
const valid={id:'evt_first',created:1,type:'session.reasoning.delta',data:payload};
for(const bad of [
 {...valid,id:'bad-prefix'}, {...valid,created:undefined}, {...valid,created:'1'},
 {...valid,created:Infinity}, {...valid,created:0},
 {...valid,data:{sessionID:'current',assistantMessageID:'bad-prefix',ordinal:0}},
 {...valid,data:{sessionID:'current',assistantMessageID:'msg_assistant'}},
 {...valid,type:'session.tool.input.delta'},
 {...valid,type:'session.tool.input.delta',data:{sessionID:'current',assistantMessageID:'msg_assistant',id:7}},
]) assert.equal(recorder.accept(bad),false);
assert.equal(recorder.accept(valid),true);
const frames=new EventFrames(event=>recorder.accept(event));
frames.feed('data: {broken PRIVATE_NEVER_LOG\\n\\n');
now=300;
const frame='data: '+JSON.stringify({id:'evt_second',created:1.5,type:'session.tool.input.delta',data:{sessionID:'current',assistantMessageID:'msg_assistant',id:'call_second',delta:'PRIVATE_NEVER_LOG'}})+'\\r\\n\\r\\n';
frames.feed(frame.slice(0,23));frames.feed(frame.slice(23));
const value=JSON.parse(readFileSync(join(process.argv[1],'activity.json'),'utf8'));
assert.equal(value.sequence,2);
assert.deepEqual(Object.keys(value).sort(),['generation','kind','observed_at','schema','sequence','session_id']);
console.log(JSON.stringify(value));
'''.replace('__MODULE__', json.dumps(module))
        result = subprocess.run(['node', '--input-type=module', '-e', script, str(self.root)],
                                capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn('PRIVATE_NEVER_LOG', result.stdout + result.stderr)
        self.assertEqual(json.loads(result.stdout)['sequence'], 2)
    def test_event_stream_reconnects_and_filters_private_wrong_session_and_bad_frames(self):
        module = pathlib.Path(d.__file__).with_name('stream_progress.mjs').as_uri()
        script = '''
import assert from 'node:assert/strict';
import http from 'node:http';
import {existsSync,readFileSync} from 'node:fs';
import {join} from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
import {startStreamProgress} from __MODULE__;
let connections=0;
let events=0;
const secret='PRIVATE_STREAM_PAYLOAD';
const password='private-controller-password';
const server=http.createServer((req,res)=>{
 if(req.headers.authorization!=='Basic '+Buffer.from('worker:'+password).toString('base64')){res.writeHead(403);res.end(secret);return;}
 connections++;
 res.writeHead(200,{'content-type':'text/event-stream'});
 const send=(type,session)=>res.write('data: '+JSON.stringify({id:'evt_'+events++,created:Date.now(),type,data:{sessionID:session,assistantMessageID:'msg_assistant',...(type==='session.tool.input.delta'?{id:'call_'+events}:{ordinal:events}),delta:secret}})+'\\n\\n');
 if(connections===1){
  send('session.reasoning.delta','other');
  res.write('data: {bad '+secret+'\\n\\n');
  res.write('data: '+JSON.stringify({type:'session.reasoning.delta',data:{sessionID:'current'}})+'\\n\\n');
  send('session.reasoning.delta','current');res.end();
 }else{
  send('session.text.delta','current');
  setTimeout(()=>{send('session.tool.input.delta','current');res.end();},400);
 }
});
await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
const progress=startStreamProgress({url:'http://127.0.0.1:'+server.address().port,password,username:'worker',sessionId:'current',control:process.argv[1]});
try{
 const path=join(process.argv[1],'activity.json');
 let metadata;
 for(let i=0;i<200;i++){
  if(existsSync(path)){metadata=JSON.parse(readFileSync(path,'utf8'));if(metadata.kind==='session.tool.input.delta')break;}
  await delay(25);
 }
 assert.equal(metadata?.sequence,3);
 assert.equal(metadata.kind,'session.tool.input.delta');
 assert.ok(connections>=2);
 assert.equal(progress.error,undefined);
 console.log(JSON.stringify({connections,metadata}));
}finally{progress.stop();await progress.done;server.closeAllConnections();await new Promise(resolve=>server.close(resolve));}
'''.replace('__MODULE__', json.dumps(module))
        result = subprocess.run(['node', '--input-type=module', '-e', script, str(self.root)],
                                capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn('PRIVATE_STREAM_PAYLOAD', result.stdout + result.stderr)
        self.assertNotIn('private-controller-password', result.stdout + result.stderr)
        self.assertGreaterEqual(json.loads(result.stdout)['connections'], 2)
    def test_event_stream_http_failure_never_reports_body_or_credentials(self):
        module = pathlib.Path(d.__file__).with_name('stream_progress.mjs').as_uri()
        script = '''
import http from 'node:http';
import assert from 'node:assert/strict';
import {setTimeout as delay} from 'node:timers/promises';
import {startStreamProgress} from __MODULE__;
let open=0;
const server=http.createServer((_req,res)=>{open++;res.on('close',()=>open--);res.writeHead(403);res.write('PRIVATE_ERROR_BODY');});
await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
const progress=startStreamProgress({url:'http://127.0.0.1:'+server.address().port,password:'PRIVATE_PASSWORD',sessionId:'current',control:process.argv[1]});
await progress.done;
for(let i=0;i<20&&open;i++)await delay(25);
assert.equal(open,0);
console.log(progress.error.message);
progress.stop();server.closeAllConnections();await new Promise(resolve=>server.close(resolve));
'''.replace('__MODULE__', json.dumps(module))
        result = subprocess.run(['node', '--input-type=module', '-e', script, str(self.root)],
                                capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('HTTP 403', result.stdout)
        self.assertNotIn('PRIVATE_ERROR_BODY', result.stdout + result.stderr)
        self.assertNotIn('PRIVATE_PASSWORD', result.stdout + result.stderr)
    def test_event_stream_cancels_retry_bodies_before_opening_more_connections(self):
        module = pathlib.Path(d.__file__).with_name('stream_progress.mjs').as_uri()
        script = '''
import http from 'node:http';
import assert from 'node:assert/strict';
import {existsSync} from 'node:fs';
import {join} from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
import {startStreamProgress} from __MODULE__;
let requests=0,open=0;
const server=http.createServer((_req,res)=>{
 requests++;open++;res.on('close',()=>open--);
 res.writeHead(503);res.write('PRIVATE_RETRY_BODY');
});
await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
const progress=startStreamProgress({url:'http://127.0.0.1:'+server.address().port,password:'PRIVATE_PASSWORD',sessionId:'current',control:process.argv[1]});
try{
 for(let i=0;i<160&&requests<3;i++)await delay(25);
 assert.ok(requests>=3);
 for(let i=0;i<20&&open;i++)await delay(25);
 assert.equal(open,0);
 assert.equal(existsSync(join(process.argv[1],'activity.json')),false);
 console.log(JSON.stringify({requests,open}));
}finally{progress.stop();await progress.done;server.closeAllConnections();await new Promise(resolve=>server.close(resolve));}
'''.replace('__MODULE__', json.dumps(module))
        result = subprocess.run(['node', '--input-type=module', '-e', script, str(self.root)],
                                capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn('PRIVATE_RETRY_BODY', result.stdout + result.stderr)
        self.assertNotIn('PRIVATE_PASSWORD', result.stdout + result.stderr)
        self.assertEqual(json.loads(result.stdout)['open'], 0)

    def test_inactivity_before_session_registration_blocks_and_preserves_checkout(self):
        self.git_fixture()
        runtime = tempfile.TemporaryDirectory(prefix='qwen-stalled-')
        self.addCleanup(runtime.cleanup)
        output = pathlib.Path(runtime.name)
        ticks = iter([0, 0, 601, 602])
        execution = d.load_workflow().execute_connected(d.workflow_api(),
            dict(id='stalled', allowed_paths=['source file.txt']), self.root, self.root/'.qwen-summary.json',
            output, dict(os.environ), [sys.executable,'-c','import time; time.sleep(30)'], clock=lambda: next(ticks))
        self.assertEqual(execution['exit_code'], 3)
        state = json.loads((output/'workflow-state.json').read_text())
        self.assertIn('ten minutes', state['blocked_reason'])
        self.assertEqual((self.root/'source file.txt').read_text(),'baseline')

    def test_cold_resume_does_not_discard_its_first_fresh_lookups(self):
        self.git_fixture()
        runtime = tempfile.TemporaryDirectory(prefix='qwen-cold-budget-')
        self.addCleanup(runtime.cleanup)
        output = pathlib.Path(runtime.name)
        (output/'concord-session.json').write_text(json.dumps({'session_id':'new-session'}))
        rows = [(str(i),'read','completed',i,i,i) for i in range(50)]
        workflow = d.load_workflow()
        with patch.object(workflow,'tool_metadata',side_effect=[rows[:40],rows]):
            execution = workflow.execute_connected(d.workflow_api(),dict(id='cold-budget',allowed_paths=['source file.txt']),
                self.root,self.root/'.qwen-summary.json',output,dict(os.environ),
                [sys.executable,'-c','import time; time.sleep(30)'],resumed=True)
        self.assertEqual(execution['exit_code'],3)
        ledger=json.loads((output/'workflow-state.json').read_text())
        self.assertIn('fifty',ledger['blocked_reason'])

    def test_unconsumed_feedback_has_an_inactivity_deadline(self):
        from types import SimpleNamespace
        response = self.root/'response.json'
        response.write_text('{}')
        ticks = iter([0, 601])
        self.assertFalse(d.load_workflow().wait_for_consumption(response,
            SimpleNamespace(poll=lambda: None), lambda: next(ticks)))

    def test_git_clean_filter_equality_cannot_hide_raw_input_changes(self):
        self.git_fixture()
        (self.root/'.gitattributes').write_text('*.txt text\n')
        source = self.root/'source file.txt'
        source.write_bytes(b'line\n')
        d.git('add','.',cwd=self.root)
        d.git('-c','user.name=Qwen Test','-c','user.email=qwen-test@example.invalid','commit','-m','text input',cwd=self.root)
        summary = self.root/'.qwen-summary-test.json'
        summary.write_text(json.dumps(dict(status='completed',changes=[],tests=[],unresolved_issues=[])))
        runtime = tempfile.TemporaryDirectory(prefix='qwen-byte-receipt-')
        self.addCleanup(runtime.cleanup)
        workflow = d.load_workflow()
        receipt,_,_ = workflow.validate_cycle(d.workflow_api(),dict(allowed_paths=['source file.txt']),
            self.root,summary,pathlib.Path(runtime.name),1,{})
        summary.unlink()
        source.write_bytes(b'line\r\n')
        d.git('add','--','source file.txt',cwd=self.root)
        self.assertEqual(d.git('diff','--cached','--name-only',cwd=self.root).strip(),'')
        current = workflow.input_manifest(d.workflow_api(),self.root,summary)
        self.assertEqual(receipt['input_blobs']['source file.txt']['git_blob'],current['source file.txt']['git_blob'])
        self.assertNotEqual(receipt['input_blobs']['source file.txt']['raw_sha256'],current['source file.txt']['raw_sha256'])
        with self.assertRaisesRegex(ValueError,'Tested input mismatch'):
            workflow.carry_receipt(d.workflow_api(),receipt,self.root,receipt['tested_head'])

    def test_carry_allows_proven_docs_only_change_but_refuses_source_changes(self):
        self.git_fixture()
        workflow = d.load_workflow()
        summary = self.root/'.qwen-summary-test.json'
        summary.write_text(json.dumps(dict(status='completed',changes=[],tests=[],unresolved_issues=[])))
        runtime = tempfile.TemporaryDirectory(prefix='qwen-receipts-')
        self.addCleanup(runtime.cleanup)
        task = dict(allowed_paths=['source file.txt'], validation_inputs=['source file.txt'],
                    validation_commands=[['validator']])
        api = d.workflow_api()
        api['execute'] = lambda *args: (0, 'pass')
        receipt, _, _ = workflow.validate_cycle(api, task, self.root, summary, pathlib.Path(runtime.name), 1, {})
        summary.unlink()
        (self.root/'docs').mkdir()
        (self.root/'docs/reference.md').write_text('documentation not read by this validator')
        d.git('add','docs',cwd=self.root)
        d.git('-c','user.name=Qwen Test','-c','user.email=qwen-test@example.invalid','commit','-m','docs',cwd=self.root)
        head = d.git('rev-parse','HEAD',cwd=self.root).strip()
        self.assertTrue(workflow.carry_receipt(api,receipt,self.root,head)['input_blobs_match'])
        (self.root/'source file.txt').write_text('different tested content')
        d.git('add','source file.txt',cwd=self.root)
        d.git('-c','user.name=Qwen Test','-c','user.email=qwen-test@example.invalid','commit','-m','source',cwd=self.root)
        with self.assertRaisesRegex(ValueError,'Tested input mismatch'):
            workflow.carry_receipt(api,receipt,self.root,d.git('rev-parse','HEAD',cwd=self.root).strip())

    def test_resume_reuses_checkout_and_rejects_task_scope_changes(self):
        from types import SimpleNamespace
        self.git_fixture()
        runtime = tempfile.TemporaryDirectory(prefix='qwen-resume-')
        self.addCleanup(runtime.cleanup)
        output = pathlib.Path(runtime.name)/'worker'
        task = dict(id='resume',description='bounded',allowed_paths=['source file.txt'],acceptance_criteria=['done'],
                    supervisor_agent_id='codex:test',concord_task_id='parent')
        seen = []
        def fake_connected(api, task, worktree, summary, output, env, argv, resumed=False, **kwargs):
            seen.append((str(worktree), resumed))
            d.save(output/'concord-session.json', {'session_id':'same-session','agent_id':'opencode:test'})
            (worktree/'source file.txt').write_text('finished' if resumed else 'partial')
            if resumed:
                self.assertIn('--session', argv)
                summary.write_text(json.dumps(dict(status='completed',changes=[],tests=[],unresolved_issues=[])))
            return dict(exit_code=0 if resumed else 3, receipts=[dict(passed=True,commands=[])] if resumed else [],
                        ignored_artifact_hashes={},control='fake',log_path='fake')
        with patch.dict(d.os.environ, {'QWEN_MCP_CONCORD':'1'}), patch.object(d,'concord_package',return_value=self.root), \
             patch.object(d,'executable',return_value='fake'), patch.object(d,'load_workflow',return_value=SimpleNamespace(execute_connected=fake_connected)):
            prior = d.run_task(task, output)
            self.assertEqual(prior['status'],'blocked')
            original_task_bytes = (output/'task.json').read_bytes()
            with self.assertRaisesRegex(ValueError,'cannot change task'):
                d.run_task(dict(task,allowed_paths=['other.txt']),output,resume_result=prior,feedback='finish')
            self.assertEqual((output/'task.json').read_bytes(), original_task_bytes)
            result = d.run_task(task,output,resume_result=prior,feedback='finish the partial work')
        self.assertEqual(result['status'],'awaiting_review')
        self.assertEqual(seen,[(prior['worktree'],False),(prior['worktree'],True)])
        self.assertEqual(result['branch'],prior['branch'])
        self.assertEqual(result['concord_session']['session_id'],'same-session')

    def test_resume_before_session_registration_resends_the_approved_brief(self):
        from types import SimpleNamespace
        self.git_fixture()
        runtime = tempfile.TemporaryDirectory(prefix='qwen-cold-resume-')
        self.addCleanup(runtime.cleanup)
        output = pathlib.Path(runtime.name)/'worker'
        task = dict(id='cold',description='the precise original outcome',allowed_paths=['source file.txt'],
                    acceptance_criteria=['original criterion'],supervisor_agent_id='codex:test',concord_task_id='parent')
        def fake_connected(api, task, worktree, summary, output, env, argv, resumed=False, **kwargs):
            if resumed:
                self.assertNotIn('--session',argv)
                text = pathlib.Path(argv[argv.index('--file')+1]).read_text()
                self.assertIn('the precise original outcome',text)
                self.assertIn('original criterion',text)
                self.assertIn('startup is repaired',text)
                d.save(output/'concord-session.json',{'session_id':'newly-created','agent_id':'opencode:test'})
                summary.write_text(json.dumps(dict(status='completed',changes=[],tests=[],unresolved_issues=[])))
            return dict(exit_code=0 if resumed else 3,receipts=[dict(passed=True,commands=[])] if resumed else [],
                        ignored_artifact_hashes={},control='fake',log_path='fake')
        with patch.dict(d.os.environ,{'QWEN_MCP_CONCORD':'1'}), patch.object(d,'concord_package',return_value=self.root), \
             patch.object(d,'executable',return_value='fake'), patch.object(d,'load_workflow',return_value=SimpleNamespace(execute_connected=fake_connected)):
            prior=d.run_task(task,output)
            self.assertNotIn('concord_session',prior)
            result=d.run_task(task,output,resume_result=prior,feedback='startup is repaired')
        self.assertEqual(result['status'],'awaiting_review')
        self.assertEqual(result['worktree'],prior['worktree'])

    def test_receipt_is_actual_input_bound_and_validation_cannot_change_source(self):
        self.git_fixture()
        workflow = d.load_workflow()
        summary = self.root / '.qwen-summary-test.json'
        summary.write_text(json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
        task = dict(id='receipt', allowed_paths=['source file.txt'], validation_commands=[['validator']])
        receipt_directory = tempfile.TemporaryDirectory(prefix='qwen-receipts-')
        self.addCleanup(receipt_directory.cleanup)
        output = pathlib.Path(receipt_directory.name)
        api = d.workflow_api()
        with patch.object(d, 'execute', return_value=(0, 'Failed: 0, Passed: 2, Skipped: 0, Total: 2')):
            api['execute'] = d.execute
            receipt, feedback, ignored = workflow.validate_cycle(api, task, self.root, summary, output, 1, {})
        self.assertTrue(receipt['passed'])
        self.assertEqual(receipt['commands'][0]['test_summaries'][0]['passed'], 2)
        self.assertEqual(receipt['tested_head'], d.git('rev-parse', 'HEAD', cwd=self.root).strip())
        self.assertEqual((output/'cycle-1/worker-report.json').read_bytes(), summary.read_bytes())
        summary.unlink()
        carried = workflow.carry_receipt(api, receipt, self.root, receipt['tested_head'])
        self.assertTrue(carried['input_blobs_match'])
        (self.root/'source file.txt').write_text('different input')
        with self.assertRaises(ValueError):
            workflow.carry_receipt(api, receipt, self.root, receipt['tested_head'])
        d.git('checkout', '--', 'source file.txt', cwd=self.root)
        summary.write_text(json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
        def mutate(*args):
            (self.root/'source file.txt').write_text('validator mutated source')
            return 0, 'ok'
        api['execute'] = mutate
        with self.assertRaisesRegex(ValueError, 'Validation modified source'):
            workflow.validate_cycle(api, task, self.root, summary, output, 2, ignored)

    def test_successful_exit_without_executed_tests_is_not_a_passing_validation(self):
        self.git_fixture()
        workflow = d.load_workflow()
        summary = self.root / '.qwen-summary-test.json'
        summary.write_text(json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
        receipt_directory = tempfile.TemporaryDirectory(prefix='qwen-receipts-')
        self.addCleanup(receipt_directory.cleanup)
        output = pathlib.Path(receipt_directory.name)
        task = dict(allowed_paths=['source file.txt'], validation_commands=[['dotnet', 'test']])
        api = d.workflow_api()
        api['execute'] = lambda *args: (0, 'No test matches the filter')
        receipt, feedback, _ = workflow.validate_cycle(api, task, self.root, summary, output, 1, {})
        self.assertFalse(receipt['passed'])
        self.assertIn('No executed-test count', feedback)

    def test_native_controller_validates_and_revises_the_same_session(self):
        self.git_fixture()
        runtime = tempfile.TemporaryDirectory(prefix='qwen-controller-')
        self.addCleanup(runtime.cleanup)
        output = pathlib.Path(runtime.name)
        package = output/'package'
        for folder in ['cli/commands', 'relay', 'domain']:
            (package/'dist'/folder).mkdir(parents=True, exist_ok=True)
        (package/'package.json').write_text('{"type":"module"}')
        (package/'dist/cli/commands/opencode-adapter.js').write_text('''
export const newOpencodeSessionId = () => 'ses_fake_' + Math.random().toString(16).slice(2);
export async function prepareSession(request) { await request('POST', '/api/session', '{}'); }
export async function startOpencodeHost() { return {stop: async () => {}}; }
''')
        (package/'dist/relay/opencode-api.js').write_text('''
export const openCodeApiRunner = (_binary, url) => async (method, path, body) =>
  (await fetch(url + path, {method, body})).text();
''')
        (package/'dist/domain/identity.js').write_text("export const agentIdForSession = (_kind, id) => 'opencode:' + id;")
        (self.root/'serve').write_text('''
const http = require('node:http');
const fs = require('node:fs');
let mcpCalls = 0;
const server = http.createServer((req, res) => {
  if (req.url.startsWith('/api/mcp?')) {
    mcpCalls++;
    fs.writeFileSync(process.env.FAKE_MCP_PROBES, String(mcpCalls));
    const data = mcpCalls === 1 ? [] : [{name:'concord',status:{status:mcpCalls === 2 ? 'pending' : 'connected'}}];
    res.setHeader('content-type','application/json'); res.end(JSON.stringify({data})); return;
  }
  if (req.url === '/api/event') {
    res.writeHead(200, {'content-type':'text/event-stream'});
    res.write(': connected\\n\\n');
    const timer=setInterval(()=>res.write(': keepalive\\n\\n'),100);
    res.on('close',()=>clearInterval(timer));
    return;
  }
  res.setHeader('content-type', 'application/json'); res.end(JSON.stringify({data: {}}));
});
server.listen(0, '127.0.0.1', () => console.log('http://127.0.0.1:' + server.address().port));
''')
        (self.root/'run').write_text('''
const fs = require('node:fs');
const args = process.argv.slice(2);
const file = args[args.indexOf('--file') + 1];
const session = args[args.indexOf('--session') + 1];
fs.appendFileSync(process.env.FAKE_RUN_LOG, JSON.stringify({session, cwd: process.cwd(), mcpProbes:Number(fs.readFileSync(process.env.FAKE_MCP_PROBES,'utf8'))}) + '\\n');
fs.writeFileSync('source file.txt', file.includes('feedback-') ? 'fixed' : 'broken');
fs.writeFileSync(process.env.FAKE_SUMMARY, JSON.stringify({status:'completed',changes:[],tests:[],unresolved_issues:[]}));
process.stdout.write('provider=' + process.env.QWEN_API_KEY.slice(0, 2));
process.stdout.write(process.env.QWEN_API_KEY.slice(2) + '\\n');
console.error('private=' + process.env.OPENCODE_PASSWORD);
console.log(JSON.stringify({apiKey:process.env.QWEN_API_KEY}));
''')
        d.git('add', 'serve', 'run', cwd=self.root)
        d.git('-c', 'user.name=Qwen Test', '-c', 'user.email=qwen-test@example.invalid', 'commit', '-m', 'fake controller', cwd=self.root)
        summary = self.root/'.qwen-summary-fake.json'
        prompt = output/'prompt.txt'
        prompt.write_text('bounded task')
        node = shutil.which('node')
        self.assertIsNotNone(node)
        task = dict(id='controller', allowed_paths=['source file.txt'], timeout_seconds=30,
                    validation_commands=[[sys.executable, '-c',
                      "from pathlib import Path; import sys; ok=Path('source file.txt').read_text()=='fixed'; print('Failed: 0, Passed: 1, Skipped: 0, Total: 1' if ok else 'Failed: 1, Passed: 0, Skipped: 0, Total: 1'); sys.exit(0 if ok else 1)"]])
        credential = 'local"key\\value'
        env = dict(os.environ, QWEN_API_KEY=credential, FAKE_SUMMARY=str(summary),
                   FAKE_RUN_LOG=str(output/'turns.jsonl'), FAKE_MCP_PROBES=str(output/'mcp-probes.txt'),
                   OPENCODE_CONFIG_CONTENT=json.dumps({'mcp': {'servers': {
                       'concord': {'timeout': {'startup': 2000, 'catalog': 2000}}}}}))
        argv = ['node', str(pathlib.Path(d.__file__).with_name('concord_run.mjs')), '--binary', node,
                '--package', str(package), '--directory', str(self.root), '--output', str(output),
                '--summary', str(summary), '--model', 'fake', '--file', str(prompt)]
        workflow = d.load_workflow()
        execution = workflow.execute_connected(d.workflow_api(), task, self.root, summary, output, env, argv)
        self.assertEqual(execution['exit_code'], 0)
        self.assertEqual([r['passed'] for r in execution['receipts']], [False, True])
        turns = [json.loads(line) for line in (output/'turns.jsonl').read_text().splitlines()]
        self.assertEqual(len(turns), 2)
        self.assertEqual({t['mcpProbes'] for t in turns}, {3})
        self.assertEqual(json.loads((output/'mcp-ready.json').read_text())['servers'], ['concord'])
        self.assertEqual(len({t['session'] for t in turns}), 1)
        self.assertEqual({t['cwd'].lower() for t in turns}, {str(self.root).lower()})
        self.assertEqual((self.root/'source file.txt').read_text(), 'fixed')
        log = pathlib.Path(execution['log_path']).read_text()
        self.assertIn('provider=[REDACTED]', log)
        self.assertIn('private=[REDACTED]', log)
        self.assertNotIn(credential, log)
        self.assertNotIn(json.dumps(credential)[1:-1], log)

        # An exception after a trusted validator must not reset its cycle budget
        # or lose the attestation of artifacts that validator produced.
        interrupted = output/'interrupted'
        interrupted.mkdir()
        summary.unlink()
        revised_command = "from pathlib import Path; Path('bin').mkdir(exist_ok=True); Path('bin/generated').write_text('built'); " + task['validation_commands'][0][2]
        task2 = dict(task, validation_commands=[[sys.executable,'-c',revised_command]])
        argv2 = list(argv)
        argv2[argv2.index('--output')+1] = str(interrupted)
        env2 = dict(env, FAKE_RUN_LOG=str(interrupted/'turns.jsonl'))
        actual_validate = workflow.validate_cycle
        def interrupted_validation(*args, **kwargs):
            actual_validate(*args, **kwargs)
            raise OSError('injected exception after completed validation')
        with patch.object(workflow,'validate_cycle',side_effect=interrupted_validation):
            with self.assertRaisesRegex(OSError,'injected exception'):
                workflow.execute_connected(d.workflow_api(),task2,self.root,summary,interrupted,env2,argv2)
        ledger = json.loads((interrupted/'workflow-state.json').read_text())
        self.assertEqual(ledger['cycles_started'],1)
        self.assertIn('bin/generated',ledger['ignored_artifact_hashes'])
        self.assertTrue(pathlib.Path(ledger['cycle_receipt_paths']['1']).is_file())
        summary.unlink()
        sid = json.loads((interrupted/'concord-session.json').read_text())['session_id']
        resumed = workflow.execute_connected(d.workflow_api(),task2,self.root,summary,interrupted,env2,
            [*argv2,'--session',sid],resumed=True)
        self.assertEqual(resumed['exit_code'],0)
        self.assertEqual(resumed['cycles_started'],3)
        self.assertEqual([r['cycle'] for r in resumed['receipts']],[2,3])
        resumed_turns = [json.loads(line) for line in (interrupted/'turns.jsonl').read_text().splitlines()]
        self.assertEqual({turn['session'] for turn in resumed_turns},{sid})
        with self.assertRaisesRegex(ValueError,'Three validation cycles exhausted'):
            workflow.execute_connected(d.workflow_api(),task2,self.root,summary,interrupted,env2,argv2,resumed=True)

    def test_unreadable_brief_rejected_before_worker_side_effects(self):
        invalid = [
            {'description': 'x' * 1801},
            {'description': 'a\n' * 1001},
            {'description': ('a' * 1000 + '\n') * 41},
            {'description': 'ž' * 901},
            {'description': 'text\0binary'},
            {'acceptance_criteria': ['criterion' * 300]},
        ]
        for fields in invalid:
            with self.subTest(fields=tuple(fields)):
                task = dict(id='bounded', description='small task', allowed_paths=['a'], acceptance_criteria=['done'])
                task.update(fields)
                output = self.root / 'rejected-output'
                with patch.object(d, 'executable') as binary, patch.object(d, 'git') as git, self.assertRaisesRegex(ValueError, 'Task brief'):
                    d.run_task(task, output)
                binary.assert_not_called()
                git.assert_not_called()
                self.assertFalse(output.exists())

    def test_prompt_redacts_escaped_credentials_in_metadata_and_instructions(self):
        key = 'a"b\\c'
        task = dict(id='redacted', description='Never retain ' + key, allowed_paths=['a'], acceptance_criteria=['Remove ' + key])
        with patch.dict(d.os.environ, {'QWEN_API_KEY': key}):
            prompt = d.worker_prompt(task, '.summary.json')
        self.assertNotIn(key, prompt)
        self.assertNotIn(json.dumps(key)[1:-1], prompt)
        self.assertEqual(prompt.count('[REDACTED]'), 2)

    def test_validation_environment_has_no_credentials(self):
        with patch.dict(d.os.environ, {'GH_TOKEN': 'hidden', 'QWEN_WORKER_ACTIVE': ''}):
            env = d.validation_environment()
        self.assertNotIn('GH_TOKEN', env)
        self.assertNotIn('QWEN_API_KEY', env)
        self.assertEqual(env['QWEN_WORKER_ACTIVE'], '1')

    def test_escaped_secret_redacted_before_serialization(self):
        with patch.dict(d.os.environ, {'QWEN_API_KEY': 'a"b\\c'}):
            target = self.root / 'secret.json'
            d.save(target, {'nested': ['a"b\\c']})
            self.assertEqual(json.loads(target.read_text())['nested'], ['[REDACTED]'])

    def test_missing_config(self):
        with patch.dict(d.os.environ, {}, clear=True), self.assertRaises(ValueError):
            d.configuration()

    def test_scope_traversal(self):
        with self.assertRaises(ValueError):
            d.validate_task(dict(id='x', description='x', allowed_paths=['../escape'], acceptance_criteria=['x']))

    def test_retry_limit(self):
        with self.assertRaises(ValueError):
            d.validate_task(dict(id='x', description='x', allowed_paths=['src'], acceptance_criteria=['x'], attempt=4))

    def test_scope(self):
        self.assertTrue(d.in_scope('src/a.cs', ['src']))
        self.assertFalse(d.in_scope('src-other/a.cs', ['src']))

    def test_invalid_summary(self):
        with self.assertRaises(ValueError):
            d.validate_summary({'status': 'complete'})

    def test_redaction(self):
        self.assertEqual(d.redact('hello secret', 'secret'), 'hello [REDACTED]')

    def test_invalid_credentials(self):
        with patch.object(d.urllib.request, 'urlopen', side_effect=urllib.error.HTTPError('url', 401, 'unauthorized', {}, None)):
            with self.assertRaisesRegex(ValueError, '401'):
                d.request_api('/models')

    def test_unreachable(self):
        with patch.object(d.urllib.request, 'urlopen', side_effect=urllib.error.URLError('offline')):
            with self.assertRaisesRegex(ValueError, 'unreachable'):
                d.request_api('/models')

    def test_invalid_model(self):
        with patch.object(d, 'request_api', return_value=io.StringIO('{"data": []}')):
            with self.assertRaisesRegex(ValueError, 'absent'):
                d.validate_api()

    def test_actual_process_timeout(self):
        with self.assertRaises(TimeoutError):
            d.execute([d.sys.executable, '-c', 'import time; time.sleep(10)'], d.ROOT, 0.1)

    def test_process_failure(self):
        code, log = d.execute([d.sys.executable, '-c', 'raise SystemExit(7)'], d.ROOT, 5)
        self.assertEqual(code, 7)

    def test_permissions(self):
        config = d.overlay({'allowed_paths': ['src'], 'mode': 'review'}, pathlib.Path('work'), pathlib.Path('report.json'))
        self.assertIn({'action': 'shell', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertIn({'action': 'edit', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertNotIn('secret', json.dumps(config))

    def test_limits_require_pair(self):
        with patch.dict(d.os.environ, {'QWEN_CONTEXT_TOKENS': '8192', 'QWEN_OUTPUT_TOKENS': ''}):
            with self.assertRaisesRegex(ValueError, 'both'):
                d.overlay({'allowed_paths': ['src']}, pathlib.Path('work'), pathlib.Path('report.json'))

    def test_configured_output_limit_overrides_opencode_cap_in_child_only(self):
        for output in ('131072', '130000'):
            with self.subTest(output=output), patch.dict(d.os.environ, {
                'QWEN_CONTEXT_TOKENS': '256000', 'QWEN_OUTPUT_TOKENS': output,
                'OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX': '32000',
            }):
                env = d.runtime_environment(self.root / output)
                self.assertEqual(env['OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'], output)
                self.assertEqual(d.os.environ['OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'], '32000')
                self.assertEqual(d.overlay()['providers']['qwen']['models']['actual-id']['limit']['output'], int(output))

    def test_unconfigured_output_preserves_opencode_cap_environment(self):
        for inherited in (None, '64000'):
            with self.subTest(inherited=inherited), patch.dict(d.os.environ, {'QWEN_OUTPUT_TOKENS': ''}):
                if inherited is None:
                    d.os.environ.pop('OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX', None)
                else:
                    d.os.environ['OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'] = inherited
                env = d.runtime_environment(self.root / str(inherited))
                self.assertEqual(env.get('OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'), inherited)

    def test_mcp_is_opt_in(self):
        with patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '', 'QWEN_MCP_GHIDRA': ''}):
            self.assertNotIn('mcp', d.overlay())

    def test_vscode_delegation_output_uses_temp_directory(self):
        tasks = json.loads((pathlib.Path(__file__).resolve().parents[2] / '.vscode/tasks.json').read_text(encoding='utf-8-sig'))
        task = next(item for item in tasks['tasks'] if item['label'] == 'Qwen: delegate task')
        self.assertEqual(task['args'][task['args'].index('--output') + 1], '${env:TEMP}/${input:qwenOutput}')
        default = next(item['default'] for item in tasks['inputs'] if item['id'] == 'qwenOutput')
        self.assertFalse(any(char in default for char in '/\\:'))

    def test_external_runtime_rejects_other_checkout_and_redirected_temp(self):
        checkout = self.root / 'other-checkout'
        checkout.mkdir()
        (checkout / '.git').write_text('gitdir: elsewhere')
        with patch.object(d, 'ROOT', self.root / 'linked-worker'):
            with self.assertRaisesRegex(ValueError, 'outside the checkout'):
                d.external_runtime(checkout / 'logs')
            with patch.object(d.tempfile, 'gettempdir', return_value=str(checkout)):
                with self.assertRaisesRegex(ValueError, 'outside the checkout'):
                    d.runtime_home('interactive')

    def test_mcp_readiness_waits_for_catalog_and_all_connections(self):
        module = pathlib.Path(d.__file__).with_name('concord_run.mjs').as_uri()
        script = '''
import assert from 'node:assert/strict';
import {waitForMcpServers} from __MODULE__;
let now=0,calls=0;
const rows=[[],[{name:'memory',status:{status:'connected'}},{name:'ghidra',status:{status:'pending'}}],
 [{name:'memory',status:{status:'connected'}},{name:'ghidra',status:{status:'connected'}}]];
const request=async(method,path)=>{
 assert.equal(method,'GET');
 assert.equal(new URL('http://localhost'+path).searchParams.get('location[directory]'),'D:/space workspace');
 return JSON.stringify({data:rows[calls++]});
};
const config={mcp:{servers:{memory:{},ghidra:{},disabled:{disabled:true}}}};
assert.deepEqual(await waitForMcpServers(request,'D:/space workspace',config,
 {now:()=>now,pause:async ms=>{now+=ms;}}),['memory','ghidra']);
assert.equal(calls,3);assert.ok(now>0);
assert.deepEqual(await waitForMcpServers(()=>{throw Error('must not query');},'unused',{}),[]);
console.log(JSON.stringify({calls,now}));
'''.replace('__MODULE__', json.dumps(module))
        result = subprocess.run(['node', '--input-type=module', '-e', script],
                                capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(result.stdout)['calls'], 3)

    def test_mcp_readiness_blocks_failed_missing_and_malformed_without_payload_leaks(self):
        module = pathlib.Path(d.__file__).with_name('concord_run.mjs').as_uri()
        script = '''
import assert from 'node:assert/strict';
import {waitForMcpServers} from __MODULE__;
const config={mcp:{servers:{ghidra:{timeout:{startup:1,catalog:1}}}}};
for(const response of [
 JSON.stringify({data:[{name:'ghidra',status:{status:'failed',error:'PRIVATE_MCP_ERROR'}}]}),
 JSON.stringify({data:[]}),JSON.stringify({data:{error:'PRIVATE_MCP_ERROR'}}),'PRIVATE_MCP_ERROR',
]){
 let now=0;
 await assert.rejects(()=>waitForMcpServers(async()=>response,'D:/workspace',config,
  {now:()=>now,pause:async ms=>{now+=ms;}}),error=>{
   assert.ok(!error.message.includes('PRIVATE_MCP_ERROR'));return true;
  });
}
console.log('blocked safely');
'''.replace('__MODULE__', json.dumps(module))
        result = subprocess.run(['node', '--input-type=module', '-e', script],
                                capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn('PRIVATE_MCP_ERROR', result.stdout + result.stderr)

    def test_mcp_only_allows_named_read_tools(self):
        with patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '1', 'QWEN_MCP_GHIDRA': '1'}):
            config = d.overlay()
        rules = config['permissions']
        self.assertIn({'action': '*', 'resource': '*', 'effect': 'deny'}, rules)
        self.assertIn({'action': 'memory_search_nodes', 'resource': '*', 'effect': 'allow'}, rules)
        self.assertIn({'action': 'ghidra_decompile_function', 'resource': '*', 'effect': 'allow'}, rules)
        for tool in ['memory_create_entities', 'memory_add_observations', 'ghidra_save',
                     'ghidra_delete_project_binary', 'ghidra_set_comment', 'ghidra_rename_function']:
            self.assertFalse(any(rule['action'] == tool for rule in rules))
        self.assertNotIn('--servers', config['mcp']['servers']['memory']['command'])
        self.assertEqual(config['mcp']['servers']['ghidra']['command'][-2:], ['--agent', 'qwen'])
        self.assertIs(config['mcp']['servers']['memory']['codemode'], False)
        self.assertIs(config['mcp']['servers']['ghidra']['codemode'], False)
        self.assertEqual(config['mcp']['servers']['memory']['timeout'],
                         {'startup': 60000, 'catalog': 60000, 'execution': 60000})
        self.assertEqual(config['mcp']['servers']['ghidra']['timeout'],
                         {'startup': 180000, 'catalog': 180000, 'execution': 180000})
        self.assertIn({'action': 'execute', 'resource': '*', 'effect': 'deny'}, rules)

    def test_mcp_output_inside_checkout_rejected_before_worktree_creation(self):
        task = dict(id='mcp', description='read', mode='review', allowed_paths=[], acceptance_criteria=['read'])
        with patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '1'}), patch.object(d, 'executable', return_value='fake'), patch.object(d, 'git') as git:
            with self.assertRaisesRegex(ValueError, 'outside the checkout'):
                d.run_task(task, self.root / 'unsafe-output')
            git.assert_not_called()

    def test_overlay_contract(self):
        config = d.overlay({'allowed_paths': ['src']}, self.root, self.root / 'summary.json')
        self.assertEqual(config['providers']['qwen']['package'], '@opencode/ai/providers/openai-compatible')
        self.assertIn({'action': 'external_directory', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertIn({'action': 'subagent', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertIn({'action': 'edit', 'resource': 'src/*', 'effect': 'allow'}, config['permissions'])
        self.assertEqual(config['providers']['qwen']['settings']['apiKey'], '{env:QWEN_API_KEY}')

    def test_concord_uses_session_identity_and_only_coordination_tools(self):
        with patch.object(d, 'concord_package', return_value=self.root / 'concord'):
            config = d.overlay(concord_enabled=True)
        server = config['mcp']['servers']['concord']
        self.assertIs(server['codemode'], False)
        self.assertEqual(server['timeout'],
                         {'startup': 30000, 'catalog': 30000, 'execution': 30000})
        self.assertEqual(server['environment'], {'CONCORD_AGENT_KIND': 'opencode', 'CONCORD_AGENT_ID': ''})
        allowed = {rule['action'] for rule in config['permissions']
                   if rule['effect'] == 'allow' and rule['action'].startswith('concord_')}
        self.assertEqual(allowed, {'concord_start_work', 'concord_inspect_work',
                                   'concord_update_work', 'concord_finish_work'})

    def test_worker_does_not_inherit_the_supervisors_concord_identity(self):
        with patch.dict(d.os.environ, {'CONCORD_AGENT_ID': 'codex:parent', 'CONCORD_AGENT_KIND': 'codex'}):
            env = d.runtime_environment(self.root / 'identity')
            self.assertNotIn('CONCORD_AGENT_ID', env)
            self.assertNotIn('CONCORD_AGENT_KIND', env)
            self.assertEqual(d.os.environ['CONCORD_AGENT_ID'], 'codex:parent')

    def test_private_server_overrides_preferred_and_legacy_credentials(self):
        module = pathlib.Path(__file__).with_name('concord_run.mjs').resolve().as_uri()
        script = ('import assert from "node:assert/strict"; '
                  'import { privateServerAuthentication } from ' + json.dumps(module) + '; '
                  'for (const inherited of ["operator-credential", "", undefined]) { '
                  'const environment = { OPENCODE_SERVER_PASSWORD: "legacy-operator" }; '
                  'if (inherited !== undefined) environment.OPENCODE_PASSWORD = inherited; '
                  'const password = privateServerAuthentication(environment); '
                  'assert.ok(password.length >= 32); '
                  'assert.notEqual(password, inherited); '
                  'assert.notEqual(password, "legacy-operator"); '
                  'assert.equal(environment.OPENCODE_PASSWORD, password); '
                  'assert.equal(environment.OPENCODE_SERVER_PASSWORD, password); }')
        before = dict(d.os.environ)
        result = d.subprocess.run(['node', '--input-type=module', '-e', script],
                                  capture_output=True, text=True, timeout=10)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(dict(d.os.environ), before)

    def test_v2_project_config_stays_disabled_despite_ambient_override(self):
        with patch.dict(d.os.environ, {'OPENCODE_CONFIG_PROJECT_DISABLE': '0'}):
            env = d.runtime_environment(self.root / 'config-isolation')
            self.assertEqual(env['OPENCODE_CONFIG_PROJECT_DISABLE'], '1')
            self.assertEqual(env['OPENCODE_DISABLE_PROJECT_CONFIG'], '1')
            self.assertEqual(d.os.environ['OPENCODE_CONFIG_PROJECT_DISABLE'], '0')

    def test_connected_worker_requires_supervisor_before_side_effects(self):
        task = dict(id='connected', description='small task', allowed_paths=['a'], acceptance_criteria=['done'])
        with patch.dict(d.os.environ, {'QWEN_MCP_CONCORD': '1'}), patch.object(d, 'git') as git, patch.object(d, 'executable') as binary:
            with self.assertRaisesRegex(ValueError, 'supervisor_agent_id'):
                d.run_task(task, self.root / 'unused')
            git.assert_not_called()
            binary.assert_not_called()

    def test_connected_prompt_explains_questions_and_identity(self):
        task = dict(id='connected', description='small task', allowed_paths=['a'], acceptance_criteria=['done'],
                    supervisor_agent_id='codex:supervisor', concord_task_id='parent-task')
        prompt = d.worker_prompt(task, 'report.json', True)
        self.assertIn('Your supervisor is codex:supervisor', prompt)
        self.assertIn('launcher identity notice', prompt)
        self.assertIn('without writing a final report', prompt)
        self.assertIn('parent task is parent-task', prompt)

    def test_recursion_denied_before_executable(self):
        with patch.dict(d.os.environ, {'QWEN_WORKER_ACTIVE': '1'}), patch.object(d, 'executable') as executable:
            with self.assertRaisesRegex(ValueError, 'Recursive'):
                d.run_task({}, self.root / 'never')
            executable.assert_not_called()

    def test_retry_requires_result_path(self):
        with self.assertRaisesRegex(ValueError, 'previous_result'):
            d.validate_task(dict(id='retry', description='fix', allowed_paths=['src'], acceptance_criteria=['a'], attempt=2))

    def test_response_read_timeout(self):
        from unittest.mock import Mock
        response = Mock()
        response.read.side_effect = TimeoutError('slow')
        with self.assertRaisesRegex(ValueError, 'read failed or timed out'):
            d.read_response(response)

    def test_git_error_retains_stderr(self):
        with self.assertRaisesRegex(ValueError, 'not a git repository'):
            d.git('status', cwd=self.root)

    def git_fixture(self):
        d.git('init', cwd=self.root)
        (self.root / '.gitignore').write_text('bin/\nobj/\n')
        (self.root / 'source file.txt').write_text('baseline')
        d.git('add', '.', cwd=self.root)
        d.git('-c', 'user.name=Qwen Test', '-c', 'user.email=qwen-test@example.invalid', 'commit', '-m', 'baseline', cwd=self.root)

    def actual_run(self, behavior, task=None, visible_markers=()):
        task = task or dict(id='actual', description=('task' * 100 + '\n') * 85, allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['done'], validation_commands=[['validator']])
        def worker(argv, cwd, timeout, env=None):
            if argv[0] == 'validator':
                self.assertNotEqual(behavior, 'worker_ignored', 'Validation must not run after ignored worker writes')
                self.assertNotIn('QWEN_API_KEY', env)
                self.assertNotIn('GH_TOKEN', env)
                self.assertEqual(env['QWEN_WORKER_ACTIVE'], '1')
                (cwd / 'bin').mkdir(exist_ok=True)
                (cwd / 'bin/result.dll').write_bytes(b'ignored binary')
                if behavior == 'validation_edit':
                    (cwd / 'source file.txt').write_text('validator changed source')
                return 0, 'pass'
            self.assertLess(sum(map(len, argv)), 2000)
            self.assertIn('--file', argv)
            prompt = pathlib.Path(argv[argv.index('--file') + 1]).read_text()
            # Reproduce the pinned OpenCode attachment reader's observed line clipping.
            visible = '\n'.join(line[:2000] for line in prompt.splitlines()[:2000])
            for marker in visible_markers:
                self.assertIn(marker, visible)
            self.assertIn(task['description'], prompt)
            summary = cwd / ('.qwen-summary-' + cwd.name[5:] + '.json')
            summary.write_text(json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
            (cwd / 'source file.txt').write_text('worker changed source')
            (cwd / 'new file.txt').write_text('new source')
            if behavior == 'worker_ignored':
                injected = cwd / 'src/X/obj/X.csproj.nuget.g.props'
                injected.parent.mkdir(parents=True)
                injected.write_text('worker-created build import')
            return 0, '{}'
        with patch.object(d, 'executable', return_value='fake'), patch.object(d, 'execute', side_effect=worker), patch.dict(d.os.environ, {'GH_TOKEN': 'must-not-inherit'}):
            return d.run_task(task, self.root / ('output-' + d.uuid.uuid4().hex))

    def test_fixture_and_final_criterion_reach_attachment_preview(self):
        self.git_fixture()
        task = dict(id='complete-brief', description=('Read this bounded instruction.\n' * 100) + 'EXACT_FIXTURE_END',
            allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['FINAL_CRITERION_REACHED'],
            validation_commands=[['validator']])
        result = self.actual_run('success', task, visible_markers=('EXACT_FIXTURE_END', 'FINAL_CRITERION_REACHED'))
        self.assertEqual(result['status'], 'awaiting_review', result)

    def test_long_brief_uses_file_beyond_windows_argument_limit(self):
        self.git_fixture()
        task = dict(id='long-brief', description=('task' * 100 + '\n') * 85,
            allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['done'], validation_commands=[['validator']])
        self.assertGreater(len(task['description']), 32767)
        result = self.actual_run('success', task, visible_markers=('Task instructions:',))
        self.assertEqual(result['status'], 'awaiting_review', result)

    def test_worker_ignored_output_blocks_validation(self):
        self.git_fixture()
        result = self.actual_run('worker_ignored')
        self.assertEqual(result['status'], 'failed')
        self.assertEqual(result['validation_results'], [])
        self.assertIn('src/X/obj/X.csproj.nuget.g.props', result['ignored_artifacts'])
        self.assertTrue(any('Ignored files created by worker' in error for error in result['errors']))
    def test_ignored_build_outputs_and_new_file_diff(self):
        self.git_fixture()
        result = self.actual_run('success')
        self.assertEqual(result['status'], 'awaiting_review', result)
        self.assertIn('bin/result.dll', result['ignored_artifacts'])
        self.assertEqual(result['worker_files_modified'], ['new file.txt', 'source file.txt'])
        diff = pathlib.Path(result['diff_location']).read_text()
        self.assertIn('new source', diff)
        self.assertNotIn('ignored binary', diff)

    def test_validation_source_edit_rejected_even_in_scope(self):
        self.git_fixture()
        result = self.actual_run('validation_edit')
        self.assertEqual(result['status'], 'failed')
        self.assertTrue(any('Validation modified source' in x for x in result['errors']))

    def test_review_mode_edits_rejected(self):
        self.git_fixture()
        task = dict(id='review', description='review', allowed_paths=[], acceptance_criteria=['report'], mode='review')
        result = self.actual_run('success', task)
        self.assertEqual(result['status'], 'failed')
        self.assertTrue(any('Unauthorized' in x for x in result['errors']))

    def test_valid_revise_retry(self):
        self.git_fixture()
        prior = self.root / 'prior.json'
        prior.write_text(json.dumps(dict(task_id='retry', attempt=1, supervisor_decision='revise')))
        task = dict(id='retry', description='bounded revision', allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['done'], attempt=2, previous_result=str(prior))
        result = self.actual_run('success', task)
        self.assertEqual(result['status'], 'awaiting_review', result)

    def test_status_and_inventory_preserve_spaced_names(self):
        self.git_fixture()
        (self.root / 'source file.txt').rename(self.root / 'renamed file.txt')
        d.git('add', '.', cwd=self.root)
        status = d.git('status', '--porcelain=v1', '-z', cwd=self.root)
        self.assertIn('renamed file.txt\x00source file.txt\x00', status)
        self.assertIn('renamed file.txt', d.inventory(self.root))

    def test_inventory_hashes_only_changed_paths_and_marks_deletion(self):
        self.git_fixture()
        with patch.object(d.hashlib, 'sha256', wraps=d.hashlib.sha256) as digest:
            self.assertEqual(d.inventory(self.root), {})
            digest.assert_not_called()
        (self.root / 'source file.txt').unlink()
        self.assertEqual(d.inventory(self.root), {'source file.txt': '<deleted>'})

    def simulated_run(self, root, name, behavior='success', validation=False):
        task = dict(id=name, description='bounded test', allowed_paths=['src'], acceptance_criteria=['a'])
        if validation:
            task['validation_commands'] = [['fake-test']]
        def fake_git(*args, cwd=None):
            if args[0] == 'worktree':
                pathlib.Path(args[4]).mkdir(parents=True)
            if args[0] == 'status':
                return '\0'.join('?? ' + p.relative_to(cwd).as_posix() for p in cwd.rglob('*') if p.is_file()) + '\0'
            return ''
        def worker(argv, cwd, timeout, env=None):
            if argv[0] == 'fake-test':
                return 1, 'failed assertion'
            if behavior == 'timeout':
                raise TimeoutError('worker timed out')
            if behavior == 'failure':
                return 2, 'failure'
            summary = next(iter([cwd / ('.qwen-summary-' + cwd.name[5:] + '.json')]))
            summary.write_text('{}' if behavior == 'invalid' else json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
            if behavior == 'unauthorized':
                (cwd / 'outside.txt').write_text('unauthorized')
            return 0, '{}'
        with patch.object(d, 'ROOT', root), patch.object(d, 'executable', return_value='fake'), patch.object(d, 'git', side_effect=fake_git), patch.object(d, 'execute', side_effect=worker):
            return d.run_task(task, root / name)

    def test_worker_lifecycle_failures_and_preservation(self):
        root = self.root
        for behavior in ('timeout', 'failure', 'invalid', 'unauthorized'):
            result = self.simulated_run(root, behavior, behavior)
            self.assertEqual(result['status'], 'failed', behavior)
            self.assertTrue(pathlib.Path(result['worktree']).exists())
            self.assertTrue(result['errors'])

    def test_validation_failure(self):
        root = self.root
        result = self.simulated_run(root, 'validation', validation=True)
        self.assertEqual(result['status'], 'failed')
        self.assertEqual(result['validation_results'][0]['exit_code'], 1)

    def test_unique_isolation(self):
        root = self.root
        a = self.simulated_run(root, 'a')
        b = self.simulated_run(root, 'b')
        self.assertNotEqual(a['worktree'], b['worktree'])
        self.assertNotEqual(a['branch'], b['branch'])
        self.assertEqual(a['status'], 'awaiting_review')

    def test_decision_reject_and_retry_requires_rejected_predecessor(self):
        root = self.root
        result = self.simulated_run(root, 'retry')
        path = root / 'retry/result.json'
        with patch.object(d.sys, 'argv', ['delegate', 'decision', '--result', str(path), '--decision', 'reject']):
            self.assertEqual(d.main(), 0)
        self.assertEqual(json.loads(path.read_text())['supervisor_decision'], 'reject')
        task = dict(id='retry', description='fix', allowed_paths=['src'], acceptance_criteria=['a'], attempt=3, previous_result=str(path))
        with patch.object(d, 'executable', return_value='fake'), self.assertRaisesRegex(ValueError, 'Retry'):
            d.run_task(task, root / 'attempt3')

    def test_uuid_branches_are_concurrent_unique(self):
        root = self.root
        d.git('init', cwd=root)
        (root / 'original.txt').write_text('supervisor state')
        d.git('add', 'original.txt', cwd=root)
        d.git('-c', 'user.name=Qwen Test', '-c', 'user.email=qwen-test@example.invalid', 'commit', '-m', 'test baseline', cwd=root)
        def worker(argv, cwd, timeout, env=None):
            summary = cwd / ('.qwen-summary-' + cwd.name[5:] + '.json')
            summary.write_text(json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
            (cwd / 'authorized.txt').write_text(cwd.name)
            return 0, '{}'
        def run(index):
            task = dict(id='task' + str(index), description='isolated', allowed_paths=['authorized.txt'], acceptance_criteria=['a'])
            return d.run_task(task, root / ('output' + str(index)))
        with patch.object(d, 'ROOT', root), patch.object(d, 'executable', return_value='fake'), patch.object(d, 'execute', side_effect=worker):
            with ThreadPoolExecutor(max_workers=2) as pool:
                results = list(pool.map(run, range(2)))
        self.assertTrue(all(r['status'] == 'awaiting_review' for r in results), results)
        self.assertNotEqual(results[0]['branch'], results[1]['branch'])
        for result in results:
            self.assertEqual((pathlib.Path(result['worktree']) / 'original.txt').read_text(), 'supervisor state')
        self.assertFalse((root / 'authorized.txt').exists())
        self.assertEqual((root / 'original.txt').read_text(), 'supervisor state')

    def test_cleanup_only_inventories(self):
        root = d.ROOT / '.claude' / 'worktrees' / ('qwen-contract-' + d.uuid.uuid4().hex[:12])
        root.mkdir(parents=True)
        (root / 'ignored-artifact').write_text('retained')
        report = root / 'result.json'
        report.write_text(json.dumps({'worktree': str(root)}))
        with patch.object(d.sys, 'argv', ['delegate', 'cleanup-inventory', '--result', str(report)]), patch('sys.stdout', new=io.StringIO()):
            self.assertEqual(d.main(), 0)
        self.assertTrue((root / 'ignored-artifact').exists())


if __name__ == '__main__':
    unittest.main()
