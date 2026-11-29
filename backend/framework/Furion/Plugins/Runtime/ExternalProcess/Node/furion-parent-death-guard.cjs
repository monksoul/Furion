'use strict';

// 宿主崩溃后轮询父进程，父进程消失时终止自己所在的进程组。
// 读取 /proc/self/stat 的进程组标识：只有本进程是组长时才按组发信号，
// 否则只终止自己，避免误伤继承来的其他进程组。
const fs = require('node:fs');
const originalParent = process.ppid;

function readOwnProcessGroup() {
    try {
        const stat = fs.readFileSync('/proc/self/stat', 'utf8');
        const closing = stat.lastIndexOf(')');
        const fields = stat.slice(closing + 2).split(' ');
        return Number.parseInt(fields[2], 10);
    } catch {
        return 0;
    }
}

if (originalParent > 1) {
    const timer = setInterval(() => {
        if (process.ppid === originalParent) {
            return;
        }

        clearInterval(timer);
        const group = readOwnProcessGroup();
        try {
            if (group > 1 && group === process.pid) {
                process.kill(-group, 'SIGTERM');
            } else {
                process.kill(process.pid, 'SIGTERM');
            }
        } catch {
            try {
                process.kill(process.pid, 'SIGTERM');
            } catch {
                process.exit(1);
            }
        }

        setTimeout(() => process.exit(1), 250).unref();
    }, 1000);
    timer.unref();
}
