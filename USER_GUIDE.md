# TaskFlow user guide

How to use TaskFlow day to day. For installing and running it, see `README.md`.

**Who can do what.** Your company admin decides what each person can use. If a button described here is missing for you, ask your admin to give you that permission (**Users → Permissions**).

- [Signing in](#signing-in)
- [Your account](#your-account)
- [Dashboard](#dashboard)
- [Projects](#projects)
- [Tasks](#tasks)
  - [Labels](#labels)
  - [Checklists](#checklists)
  - [Dependencies ("waits on")](#dependencies-waits-on)
  - [Watching a task](#watching-a-task)
  - [Repeating tasks](#repeating-tasks)
  - [Task templates](#task-templates)
- [Sprints and the board](#sprints-and-the-board)
- [Task list, calendar and timesheet](#task-list-calendar-and-timesheet)
- [Notifications](#notifications)
- [For company admins](#for-company-admins)
- [For the SuperAdmin](#for-the-superadmin)

---

## Signing in

- **Your company's address.** Use your company's own link, e.g. `https://yourcompany.tasks.example.com`. It's in your welcome email. Bookmark it. Only your company's people can sign in there.
- **Password.** Your admin creates your account. If you forget your password, click **Forgot password?** on the sign-in page, or ask your admin to reset it.
- **Show password.** The eye button in the password box shows what you typed.
- **Continue with Google.** If the button is there, you can sign in with the Google account that uses the same email as your TaskFlow account.
- **Two-factor sign-in.** If it's on, after your password you'll be asked for the 6-digit code from your authenticator app. Lost your phone? Use one of your recovery codes, or ask your admin.

## Your account

Open the menu at the bottom of the sidebar (your name).

- **Profile:** change your name or email. A new email must be confirmed from the link we send to it.
- **Two-factor sign-in:** scan the QR code with an authenticator app (Google Authenticator, Microsoft Authenticator...), enter a code, and **save your recovery codes** somewhere safe. Admins must turn it on.
- **Theme:** Light, Dark or System. It's saved on your account, so it follows you to every device.
- **Change password** and **Log out**.

## Dashboard

The first page after sign-in.

- **Employees:** your tasks, what's due soon, priority tasks and your recent activity.
- **Admins:** the whole company:
  - active, completed-today and overdue counts (click a number to see those tasks);
  - team workload;
  - recent activity.

Click anywhere on a task in these lists (priority tasks, deadlines, recent activity, your focus task) to open it.

## Projects

**Projects** in the sidebar.

- **Open a project:** click anywhere on its row. The Edit and Archive buttons still do their own thing.
- **Tabs in a project:**
  - **Overview:** progress and dates.
  - **Backlog:** every task not yet in a sprint, shown as a tree (Epic → Feature → Story/Bug → Task). Click anywhere on a task to open it. Use the ↑ ↓ buttons to reorder; items move among their siblings. Tick tasks to add them to a sprint together.
  - **Sprints:** click anywhere on a sprint card to open it. The **⋮** menu has Edit and Delete.
  - **Members:** who works on the project, their role and daily capacity.

## Tasks

**New task** (top bar, or from a project or sprint). Fill in title, assignee, priority, type, due date and estimates. Optionally:
- **Parent task:** builds the hierarchy, e.g. a Task under a Story. A bigger kind can contain a smaller one, never the reverse.
- **Labels:** see below.

**On a task's page:**
- **Update Status:** pick a status and click Update.
- **Log time:** enter hours worked. Actual hours go up, Remaining goes down, and it shows on the timesheet.
- **Sub-items:** everything underneath, with a "done of total" bar that counts every level.
- **Comments:** to notify someone specific, choose them under **Notify people**.
- **Attachments:** upload or download files.
- **Activity:** the history of every change.

### Labels

Short tags such as `frontend`, `urgent` or `client-a` that make tasks easy to group and find.

**Add labels**
1. Open the task and click **Edit**. Labels are also on the New task form.
2. In **Labels**, type them separated by commas, e.g. `frontend, urgent`. Labels already used in your company are listed under the box, so you can reuse them.
3. Click **Save**.

Labels are saved in lowercase, without duplicates. A task can have up to 10, each up to 30 characters. Each label always gets the same colour, so `urgent` looks the same everywhere.

**Where you see them:** on the task page, in the task list and on sprint board cards.

**Filter by label**
- **Task list:** choose a label in the **All Labels** box and click **Filter**. **Export CSV** exports the same filtered tasks.
- **Sprint board:** choose a label in the **All labels** box at the top of the Board tab.

**Remove a label:** edit the task, delete it from the box and save.

### Checklists

Small steps inside a task you can tick off, without creating separate tasks. For example, "Design the screens", "Build the page" and "Test on phones".

1. Open the task. The **Checklist** card is on the right.
2. Type a step in **Add a step** and press Enter or click **Add**. The box clears so you can add the next one.
3. **Tick** a step when it's done. It's crossed out and the bar shows "2 of 3 done".
4. Click **×** to remove a step.

Ticking, adding and removing happen instantly, without reloading the page. If someone else changed the same checklist at that moment, you'll see a short message and the latest list; just click again. Sprint board cards show progress as **☑ 2/3**.

### Dependencies ("waits on")

Use this when one task can't start until another is finished. For example, "Portal UI" waits on "Portal API".

**Link two tasks**
1. Open the task that has to wait ("Portal UI").
2. In the **Dependencies** card, under **Waits on**, choose the task it waits on ("Portal API") and click **Add**. The list shows open tasks from the same project.
3. To remove the link, click **×** next to it.

Adding and removing links happens without reloading the page.

**What happens next**
- While "Portal API" isn't completed, "Portal UI" is **blocked**:
  - It shows a 🔒 on the sprint board and in the task list.
  - Point at the 🔒 to see what it waits on, e.g. "Waits on: Portal API (In progress)".
- "Portal API" lists "Portal UI" under **Waiting on this task**, so whoever works on it knows someone is waiting.
- If you try to move a blocked task forward, TaskFlow asks first: "This task waits on Portal API (Pending). Change its status anyway?" This applies to the status on its page, dragging it on the board, or its **Move to** menu.
  - **Cancel** leaves it where it was.
  - **Move anyway** / **Change anyway** goes ahead. Sometimes work really does start early, so it's a warning, not a lock.
- When "Portal API" is marked **Completed**, the 🔒 disappears and the assignee of "Portal UI" is notified: "'Portal UI' is ready to start: 'Portal API' is done." If a task waits on several tasks, this happens when the **last** one is done.

**Tasks can't wait on each other in a circle.** If UI waits on API, then API can't wait on UI, directly or through other tasks. TaskFlow explains why if you try.

**Find blocked work**
- **Task list:** tick **Blocked only** and click **Filter**.
- **Sprint board:** turn on **Blocked only** at the top of the Board tab. It's shown when the sprint has blocked tasks.

### Watching a task

Follow a task you care about, even if it isn't yours. For example, a manager following an important delivery, or a tester waiting for a fix.

1. Open the task.
2. Click **Watch** at the top, next to **Edit**. It turns into **Watching**, with the number of people watching. Point at it to see who they are.
3. To stop, click **Watching** again.

The button changes straight away, without reloading the page. Anyone who can see the task can watch it; it only changes their own notifications.

**What watchers are told** (bell, and email if you have email copies on):
- status changes, including when the task is completed;
- new comments;
- due date and priority changes.

You're never notified about your own changes. Personal notices like "You have been assigned" still go only to the person they're about.

### Repeating tasks

For work that comes back regularly, like "Weekly report", "Back up the server" or "Send invoices".

1. Create the task as usual (or **Edit** an existing one).
2. In **Repeats**, choose **Every working day**, **Every week**, **Every 2 weeks** or **Every month**.
3. Give it a **Due date** for the first time it's due, and save.

**What happens:** when you mark the task **Completed**, TaskFlow creates the next one straight away:
- it has the same title, description, assignee, priority, project, labels and estimate;
- its checklist steps are all unticked again;
- it's due one interval after the previous due date. If the task was completed late, it moves forward until the date is in the future, so it never starts out overdue;
- **Every working day** skips your company's weekend days (set in Company Settings);
- it stays in the same sprint while that sprint is open, otherwise it goes to the project backlog;
- the assignee is notified: "'Weekly report' is back, due Mon 14 Dec".

The repeat moves to the new task, so the task list shows 🔁 only on the current one. Reopening and completing an old one doesn't create another.

**Stop repeating:** edit the current task, set **Repeats** to **Doesn't repeat** and save.

### Task templates

For sets of tasks you create again and again, like "New client onboarding" with its kick-off call, access setup and training.

**Make a template**
1. Build the set once as real tasks: a top item (for example a Story or Epic) with its sub-items underneath. Add checklists, labels and estimates as you like.
2. Open the top item and click **Save as template** (top right).
3. Give it a name and click **Save template**. It saves that task and everything under it, at every level.

**Use a template**
1. Open the project, go to the **Backlog** tab, and click **From template**. Or open **Templates** in the sidebar.
2. On the template, choose the **Project** and who to **Assign to**, then click **Create tasks**.
3. The whole set appears in the project's backlog:
   - with the same structure, labels and estimates;
   - with every checklist step unticked;
   - with the status set to your default.

   The person it's assigned to gets one notification.

**Manage templates:** **Templates** in the sidebar lists them with a preview. The 🗑 button deletes one; tasks already created from it stay as they are. To change a template, edit the tasks and save them as a new template, then delete the old one.

## Sprints and the board

Open a sprint from its project's **Sprints** tab.

- **Overview:**
  - totals, story points done and remaining hours;
  - the **burndown** chart: the dashed line is the ideal pace, the solid line is the real one;
  - each member's **capacity** for the days left.
- **Tasks:** every sprint task, with a status dropdown.
- **Board:** a column per status.
  - **Move a card:** drag it, or use its **Move to** menu, which also works with the keyboard and on phones.
  - **Phones:** the board shows one column at a time; swipe sideways.
  - **Filters** at the top: type, label and **Blocked only**.
  - **Column limits:** a column with a board limit shows "count / limit" and turns amber when it's over (set in Task Status).
  - **On each card:** type, priority, story points, remaining hours, assignee, due date, labels, ☑ checklist progress and 🔒 when blocked.
  - **Live:** when someone else moves a card, your board updates by itself.
- **Plan the sprint:** on the sprint's **Tasks** tab, click **Sprint Planning** to choose which backlog tasks go into it, then **Start Sprint**.
- **Complete Sprint:** choose where unfinished tasks go (the backlog or another sprint), then complete it. Completed sprints feed the project's velocity chart.
- **Retrospective tab:** after (or during) the sprint, the team writes down **What went well**, **What to improve** and **Actions** for next time, then clicks **Save retrospective**. It stays with the sprint, so you can look back at it later. A ✓ on the tab means it's been written. People who can't manage sprints can read it but not change it.

## Task list, calendar and timesheet

- **Tasks** (sidebar): every task you can see. Click anywhere on a row to open the task; its View and Edit buttons still work as before.
  - **Filters:** search, person, status, priority, project, type, label and blocked only. Overdue tasks are highlighted.
  - **Export CSV:** downloads the filtered list for Excel.
  - **Change many tasks at once:** tick the boxes at the start of the rows (the box in the header ticks the whole page). In the bar above the table, choose any of:
    - **Status…**
    - **Assign to…**
    - **Add label…** (type one)
    - **Remove label…**

    Then click **Apply**. Everything behaves as if you changed each task yourself: completing tasks sets their completion date, notifies people and creates the next one of repeating tasks. You can change up to 200 tasks at a time.
- **Calendar:** tasks by due date for the month. Overdue tasks are red; completed tasks are struck through.
- **Timesheet:** hours logged per person per day for a week. Admins see everyone; others see themselves.

## Notifications

- **The bell** shows new notifications live: task assigned, status changes, comments, mentions, due tomorrow, overdue, "task unblocked", and updates on tasks you [watch](#watching-a-task).
- **Opening one:** click it to go to the task.
- **Email copies:** the **Notifications** page has a switch, "Also email me my notifications". Emails include an **Open in TaskFlow** link.
- **Weekly summary email:** every Monday morning (from 8:00 your company's time) you get one email with your open tasks: what's **overdue**, what's **due this week**, and everything else, each linked to its task. Company admins also get a **team overview**: open, overdue and completed-last-week counts, and open and overdue tasks per person. Nothing is sent if you have no open tasks (admins always get it). It uses the same switch: turn off "Also email me my notifications" to stop it.

## For company admins

- **Users:** add people (they get a welcome email), deactivate or reactivate them, reset passwords, and change names or emails.
  - **Reset password** also turns off their two-factor sign-in, for people who lost their phone.
- **Users → Permissions:** choose what each employee can use. You can only give what your company has.
- **Project Roles:** add your company's own roles on top of the built-in ones.
- **Task Status / Task Priority:** names, colours and order.
  - The colour picker warns when a colour would be hard to see in light or dark mode.
  - One status is the default for new tasks.
  - **Board limit** (Task Status list): the most tasks a column should hold on the sprint board, e.g. 3 for "In Progress". Type a number and click **Save**; leave it empty for no limit. On the board, that column shows "4 / 3" and turns amber when it holds more than its limit, a sign the team is starting more than it finishes. It's a warning: cards can still be moved there.
- **Company Settings:**
  - **Company details.**
  - **Logo:** PNG, JPEG or WebP, up to 512 KB. It shows in the sidebar for everyone, on your sign-in page and as the browser tab icon.
  - **Time zone:** decides "today", overdue and reminder times.
  - **Weekend days:** sprint capacity skips them.
  - **Your company's address:** shown here; your SuperAdmin sets it.
- **Audit log:** who added, changed or removed people and settings. You can filter it and export it to CSV.
- **Reports** (sidebar): how the team is doing over the last 4, 8, 12 or 26 weeks, for all projects or one. Pick the period and project at the top. Each report has a **CSV** button to download it for Excel.
  - **Tasks completed per person:** how many tasks each person finished each week (Monday to Sunday), busiest first.
  - **Hours logged per project:** the time people logged on each project's tasks in the period, and who logged it.
  - **Days from created to done:** on average, how long tasks completed in the period took from being created to being completed, overall and per type (Task, Bug, Story...).
  - **Overdue tasks at the end of each week:** how many open tasks were past their due date on each Sunday night. Going down is good.

## For the SuperAdmin

- **Companies:**
  - add, edit and deactivate companies;
  - set a company's **web address** (e.g. `lumbini` → `lumbini.tasks.example.com`);
  - **Add admin** for a company;
  - **Features:** choose what the company can use.
- **View as:** open a company read-only, to see what they see. Use the banner's **Exit** to leave.
