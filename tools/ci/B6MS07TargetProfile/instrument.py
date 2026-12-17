"""Generate profiling-only TargetProducer source in a disposable worktree.
Never modify the tracked checkout. Exact anchors fail closed.
"""
import pathlib, sys
p=pathlib.Path(sys.argv[1])/"src/MPC.Application/Inventory/TargetProducer.cs"
s=p.read_text(encoding="utf-8-sig")
def insert(anchor, replacement):
    global s
    if s.count(anchor)!=1: raise RuntimeError("instrumentation anchor count: "+anchor)
    s=s.replace(anchor,replacement,1)
insert("        internal TargetData Run()","""        private long _profileAllocated;
        private long _profileTicks;
        private void ProfileStart()
        {
            _profileAllocated = GC.GetTotalAllocatedBytes(true);
            _profileTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        private void ProfileEnd(string name)
        {
            long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - _profileTicks;
            long allocated = GC.GetTotalAllocatedBytes(true) - _profileAllocated;
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            process.Refresh();
            Console.Error.WriteLine("MS07_PHASE " + System.Text.Json.JsonSerializer.Serialize(new
            {
                Name = name, AllocatedBytes = allocated,
                ElapsedMs = ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency,
                WorkingSetBytes = process.WorkingSet64, PeakWorkingSetBytes = process.PeakWorkingSet64,
                ManagedHeapApproxBytes = GC.GetTotalMemory(false),
                Rows = _rows.Count, IncomingKeys = _incoming.Count, Reasons = _reasons.Count
            }));
        }

        internal TargetData Run()""")
insert("            var groups = _inventory.Entities", "            ProfileStart();\n            var groups = _inventory.Entities")
insert("            // Include incomplete/unknown records", "            ProfileEnd(\"RowConstruction\");\n            ProfileStart();\n            // Include incomplete/unknown records")
insert("            foreach (var (id, row) in _rows)\n", "            ProfileEnd(\"ReverseIndex\");\n            ProfileStart();\n            foreach (var (id, row) in _rows)\n")
insert("            foreach (var (id, row) in _rows.Where", "            ProfileEnd(\"FieldValidation\");\n            ProfileStart();\n            foreach (var (id, row) in _rows.Where")
insert("            Bind();", "            ProfileEnd(\"ContextValidation\");\n            ProfileStart();\n            Bind();")
insert("            PresentationAndOwnership();", "            ProfileEnd(\"Binding\");\n            ProfileStart();\n            PresentationAndOwnership();\n            ProfileEnd(\"PresentationOwnership\");\n            ProfileStart();")
insert("            return new(_root, _geometry, _main, _context, _inventory.TotalEntityCount, _guardCalled, binding, _compatibility, _reasons);", """            var result = new TargetData(_root, _geometry, _main, _context, _inventory.TotalEntityCount, _guardCalled, binding, _compatibility, _reasons);
            ProfileEnd("TargetData");
            return result;""")
p.write_text(s,encoding="utf-8")
