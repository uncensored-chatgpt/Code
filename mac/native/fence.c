// fence <app pid> first|all <program> [arguments]
//
// Runs a program in a process group of its own and makes sure nothing of it stays behind:
//   first  when the program ends, whatever it left running is ended too, and a line says so
//   all    waits until everything the program started has ended
// When the app itself goes away, also by a crash, the whole group is ended at once.
#include <errno.h>
#include <libproc.h>
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/event.h>
#include <sys/wait.h>
#include <unistd.h>

static int others(pid_t *list, int room) {
    int bytes = proc_listpids(PROC_PGRP_ONLY, (uint32_t)getpid(), list, room * (int)sizeof(pid_t));
    int n = 0;
    for (int i = 0; i < bytes / (int)sizeof(pid_t); i++)
        if (list[i] > 0 && list[i] != getpid()) list[n++] = list[i];
    return n;
}

int main(int argc, char **argv) {
    if (argc < 4) return 64;
    pid_t app = (pid_t)atoi(argv[1]);
    int all = strcmp(argv[2], "all") == 0;
    setpgid(0, 0);

    int queue = kqueue();
    struct kevent watch;
    EV_SET(&watch, app, EVFILT_PROC, EV_ADD, NOTE_EXIT, 0, NULL);
    if (kevent(queue, &watch, 1, NULL, 0, NULL) < 0 && errno == ESRCH) return 70;

    pid_t child = fork();
    if (child < 0) { perror("fork"); return 71; }
    if (child == 0) {
        close(queue);
        execvp(argv[3], argv + 3);
        fprintf(stderr, "%s: %s\n", argv[3], strerror(errno));
        _exit(127);
    }

    int status = 0, ended = 0;
    static pid_t list[4096];
    while (!ended || (all && others(list, 4096) > 0)) {
        if (!ended && waitpid(child, &status, WNOHANG) == child) { ended = 1; continue; }
        struct kevent got;
        struct timespec wait = { 0, 20 * 1000 * 1000 };
        if (kevent(queue, NULL, 0, &got, 1, &wait) > 0 && got.ident == (uintptr_t)app)
            killpg(getpid(), SIGKILL);      // this program included
    }
    if (!all) {
        int left = 0;
        // The last parts of a pipeline may need a moment to finish by themselves.
        for (int i = 0; i < 25 && (left = others(list, 4096)) > 0; i++) usleep(20 * 1000);
        for (int i = 0; i < left; i++) kill(list[i], SIGKILL);
        if (left > 0) {
            printf("\n[%d process%s this command left running in the background %s stopped. Commands cannot leave anything running.]\n",
                   left, left == 1 ? "" : "es", left == 1 ? "was" : "were");
            fflush(stdout);
        }
    }
    return WIFEXITED(status) ? WEXITSTATUS(status) : 128 + WTERMSIG(status);
}
