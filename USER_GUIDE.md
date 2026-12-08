# TaskFlow user guide

How to use TaskFlow day to day. For installing and running it, see `README.md`.

**Who can do what.** Your company admin decides what each person can use. If a button described here is missing for you, ask your admin to give you that permission (**Users → Permissions**).

- [Signing in](#signing-in)
- [Your account](#your-account)
- [Getting help](#getting-help)
- [Dashboard](#dashboard)
- [Projects](#projects)
  - [Roadmap and milestones](#roadmap-and-milestones)
- [Tasks](#tasks)
  - [Labels](#labels)
  - [Checklists](#checklists)
  - [Dependencies ("waits on")](#dependencies-waits-on)
  - [Watching a task](#watching-a-task)
  - [Repeating tasks](#repeating-tasks)
  - [Custom fields](#custom-fields)
  - [Task templates](#task-templates)
- [Sprints and the board](#sprints-and-the-board)
- [Task list, calendar and timesheet](#task-list-calendar-and-timesheet)
- [Notifications](#notifications)
- [For company admins](#for-company-admins)
- [For the SuperAdmin](#for-the-superadmin)
  - [Plans and billing](#plans-and-billing)

---

## Signing in

- **Your company's address.** Use your company's own link, e.g. `https://yourcompany.tasks.example.com`. It's in your welcome email. Bookmark it. Only your company's people can sign in there.
- **Password.** Your admin creates your account. If you forget your password, click **Forgot password?** on the sign-in page, or ask your admin to reset it.
- **Show password.** The eye button in the password box shows what you typed.
- **Continue with Google.** If the button is there, you can sign in with the Google account that uses the same email as your TaskFlow account.
- **Two-factor sign-in.** If it's on, after your password you'll be asked for the 6-digit code from your authenticator app. Lost your phone? Use one of your recovery codes, or ask your admin.
- **New company? Start a free trial.** If the sign-in page shows **Start a free trial for your company**, you can sign your company up yourself:
  1. Click the link.
  2. Enter your company's name, your name, your work email and a password.
  3. Click **Start free trial**.

  You become the company's admin, and the free trial starts at once. The page says which plan and for how many days. First you'll set up two-factor sign-in, which every admin needs. Then add your team under Users (**Add user**). Before the trial ends, pay from Billing to keep going.

## Your account

Open the menu at the bottom of the sidebar (your name).

- **Profile:** change your name or email. A new email must be confirmed from the link we send to it.
- **Two-factor sign-in:** scan the QR code with an authenticator app (Google Authenticator, Microsoft Authenticator...), enter a code, and **save your recovery codes** somewhere safe. Admins must turn it on.
- **Theme:** Light, Dark or System. It's saved on your account, so it follows you to every device.
- **Change password** and **Log out**.

## Getting help

- **Help & support** (bottom of the sidebar): this guide inside TaskFlow. Pick a topic on the left, or type in **Search help** to find every topic that mentions a word, such as "leave" or "export".
- **The ? button** (top bar, on every page): opens the help for the page you're on.
- **Keyboard shortcuts:** press **?** anywhere (not while typing in a box) to see them all:
  - **/** or **Ctrl K**: search tasks.
  - **N**: new task.
  - **G** then a letter: go to a page: **D** Dashboard, **T** Tasks, **P** Projects, **C** Calendar, **S** Timesheet, **H** Help & support. Only pages you can open work.
  - Shortcuts don't work while you're typing in a box. Press **Esc** to leave the box first.

- **Need more help?** On the same page you'll find your company admins (they decide what you can see and do) and, if your TaskFlow provider has set it up, their support email or phone.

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

### Roadmap and milestones

Click **Roadmap** at the top of a project. It shows the project's Epics, each with its Features under it, on a timeline by month.

- **Bars** run from the item's start date to its due date. If an item has no start date, its bar starts on the day it was created.
  - The **filled part** of a bar is how much of the work under it is done. The numbers next to it, such as "3/5", say the same.
  - **Red** bars are past their due date and not done. A finished item has a completely filled bar.
  - **Faded, dashed** bars have no due date yet; they're drawn up to today.
- **The solid red line** is today.
- **Milestones** are key dates, such as a release or a client demo. Each shows as a ◆ at the top and a dashed line down the timeline. Hover over the ◆ to see its name.
  - **Add one:** under **Milestones**, type a **Name**, pick a **Date** and click **Add milestone**.
  - **Remove one:** click **Remove** next to it.
  - You need the "Create, edit and archive projects" permission to add or remove milestones. Everyone who can see the project can see the roadmap.
- **Getting items onto the roadmap:** create a task with the type **Epic** or **Feature**, and give it a start date and a due date. Features show under the Epic they belong to.
- **On a phone:** swipe the timeline sideways.


## Tasks

**New task** (top bar, or from a project or sprint). Fill in title, assignee, priority, type, due date and estimates. Optionally:
- **Parent task:** builds the hierarchy, e.g. a Task under a Story. A bigger kind can contain a smaller one, never the reverse.
- **Labels:** see below.

**On a task's page:**
- **Update Status:** pick a status and click Update.
- **Log time:** enter hours worked. Actual hours go up, Remaining goes down, and it shows on the timesheet.
- **Timer:** instead of adding up hours yourself, click **▶ Start timer** when you start working on a task.
  - The running time shows in the top bar on every page, with a ■ stop button.
  - Click **■ Stop timer** (on the task, or in the top bar) when you're done. The time is logged on the task, rounded to the nearest quarter hour, just like **Log time**.
  - You can have one timer at a time: starting it on another task stops and logs the first one.
  - Under 5 minutes logs nothing.
  - If a timer ran more than 12 hours (left on overnight), nothing is logged; log the real time with **Log time**.
- **Sub-items:** everything underneath, with a "done of total" bar that counts every level.
- **Comments:** to notify someone specific, choose them under **Notify people**.
- **Attachments:** upload or download files. Pictures (PNG, JPEG, GIF, WebP) show as small thumbnails; click one to open it full size. Pictures and PDFs have a 👁 **View** button that opens them in a new tab without downloading. Other files (and anything that isn't really a picture or PDF) download as before.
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

### Custom fields

Your company can add its own boxes to tasks, such as **Client**, **Version** or **Go-live date** (your company admin sets them up in Company Settings).

- **Fill them in:** they're at the bottom of the task form when you create or edit a task. All are optional.
- **See them:** on the task page, under Labels. A box nobody filled in shows "None".
- **Export:** each field is a column in the Tasks **Export CSV**.
- **Repeating tasks:** the next one copies the values.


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
  - each member's **capacity** for the days left, minus any leave they've added on the **Calendar**.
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
  - **Search** (the box at the top of every page, or press Ctrl K) looks in task titles, descriptions, labels and comments, so "invoice" also finds a task where someone commented about the invoice.
  - **Export CSV:** downloads the filtered list for Excel.
  - **Change many tasks at once:** tick the boxes at the start of the rows (the box in the header ticks the whole page). In the bar above the table, choose any of:
    - **Status…**
    - **Assign to…**
    - **Add label…** (type one)
    - **Remove label…**

    Then click **Apply**. Everything behaves as if you changed each task yourself: completing tasks sets their completion date, notifies people and creates the next one of repeating tasks. You can change up to 200 tasks at a time.
  - **Saved filters:** to keep a filter you use often, such as "My open bugs":
    1. Set the filters and click **Filter**.
    2. Type a name in the **Name this filter** box and click **Save filter**.

    It then shows in the sidebar under **Tasks**; click it to open that list in one step. Saved filters are your own; nobody else sees them. You can keep up to 10. To remove one, click the **×** next to its name above the task list. Saving with a name you already used replaces that filter.

- **Calendar:** tasks by due date for the month. Overdue tasks are red; completed tasks are struck through.
  - **Leave:** blue "Away: name" lines show who's off on each day.
    - **Add your leave:** in the **Leave** box under the calendar, pick **From** and **To** (the same day for one day off), add a **Note** if you like, such as "Dashain", and click **Add leave**.
    - **Admins** also see a **Person** box, to add leave for anyone.
    - **Remove leave:** click **Remove** next to it in the list. You can remove your own leave; admins can remove anyone's.
    - **Sprint capacity:** leave days are taken out of that person's capacity on the sprint's **Overview**, which shows "on leave 3 day(s)" next to their name.

- **Timesheet:** hours logged per person per day for a week. Admins see everyone; others see themselves.

## Notifications

- **The bell** shows new notifications live: task assigned, status changes, comments, mentions, due tomorrow, overdue, "task unblocked", and updates on tasks you [watch](#watching-a-task).
- **Opening one:** click it to go to the task.
- **Messages from TaskFlow:** sometimes a blue (news) or yellow (warning) bar appears at the top of every page, for example about planned maintenance. Click the **×** at its end to close it; it stays closed in that browser.
- **Email copies:** the **Notifications** page has a switch, "Also email me my notifications". Emails include an **Open in TaskFlow** link.
- **Weekly summary email:** every Monday morning (from 8:00 your company's time) you get one email with your open tasks: what's **overdue**, what's **due this week**, and everything else, each linked to its task. Company admins also get a **team overview**: open, overdue and completed-last-week counts, and open and overdue tasks per person. Nothing is sent if you have no open tasks (admins always get it). It uses the same switch: turn off "Also email me my notifications" to stop it.

## For company admins

**Getting started:** a new company's dashboard shows a short checklist: add your company details, add your people, create your first project, plan a sprint, add tasks. Each step ticks itself off once it's done and links to the page where you do it. It disappears when everything is done, or click **Hide**.

- **Users:** add people (they get a welcome email), deactivate or reactivate them, reset passwords, and change names or emails.
  - **Reset password** also turns off their two-factor sign-in, for people who lost their phone.
- **Users → Permissions:** choose what each employee can use. You can only give what your company has.
- **Project Roles:** add your company's own roles on top of the built-in ones.
- **Task Status / Task Priority:** names, colours and order.
  - The colour picker warns when a colour would be hard to see in light or dark mode.
  - One status is the default for new tasks.
  - **Board limit** (Task Status list): the most tasks a column should hold on the sprint board, e.g. 3 for "In Progress". Type a number and click **Save**; leave it empty for no limit. On the board, that column shows "4 / 3" and turns amber when it holds more than its limit, a sign the team is starting more than it finishes. It's a warning: cards can still be moved there.
- **Company Settings → Custom task fields:** your own boxes on every task (up to 15).
  - **Add one:** type a **Name**, pick a **Type** and click **Add field**:
    - **Text:** any short text, up to 200 characters.
    - **Number:** numbers only, e.g. a cost.
    - **Date:** a date picker.
    - **Choice (a list):** people pick one of your choices. Type at least two in **Choices**, separated by commas, e.g. "Web, Mobile, Desktop".
  - **Remove one:** click **Remove**. What's been filled in for it on tasks is deleted too, so export your tasks first if you need it.
  - Adding and removing fields is written in the audit log.

- **Company Settings:**
  - **Company details:** name, email, phone, address, and an optional **PAN/VAT number**, which is printed on your invoices and receipts.
  - **Logo:** PNG, JPEG or WebP, up to 512 KB. It shows in the sidebar for everyone, on your sign-in page and as the browser tab icon.
  - **Time zone:** decides "today", overdue and reminder times.
  - **Weekend days:** sprint capacity skips them.
  - **Your company's address:** shown here; your SuperAdmin sets it.
  - **Your plan:** the top of Company Settings shows your plan and how much of it you use, e.g. "2 of 5 active people · 3 of 3 projects". At the limit you can't add people or projects until you deactivate someone, archive a project, or move to a bigger plan.
- **Billing** (button at the top of Company Settings): your plan, price and status (trial, paid until, overdue), your payments with printable receipts, and the history of your subscription. To pay:
  - **Change plan** (on Billing): the table lists every plan with its people, projects and prices. Your current plan is marked **Your plan**.
    1. On the plan you want, choose **Monthly** or **Yearly**.
    2. Click **Switch**. On your own plan the button is **Change billing**; use it to move between monthly and yearly.
    3. Confirm.

    The new limits apply straight away. The new price applies from your next payment, and the Khalti and eSewa buttons show it at once. An unpaid invoice at the old price is cancelled. A smaller plan only works if your active people and projects fit in it. If they don't, deactivate people or archive projects first. Every change is on your billing timeline. If your company has its own deal, or isn't billed, ask TaskFlow to change your plan instead.
  - **Pay with Khalti** (when it's offered): click the purple button, pay on Khalti's page, and you come straight back. The payment is checked with Khalti and recorded at once, with a receipt, and any read-only mode or banner lifts straight away. It pays one month or one year, whichever your plan is billed by. If you closed the page before coming back, open Billing again: TaskFlow checks with Khalti (it also checks every hour).
  - **Pay with eSewa** (when it's offered): click the green button, sign in to eSewa and pay, and you come straight back. It works the same way as Khalti: checked with eSewa, then recorded with a receipt.
  - **Or** pay by bank transfer, eSewa or cash and tell your TaskFlow contact; they record it and it shows up here.
  - **Invoices:** TaskFlow may send you an invoice automatically some days before your trial or paid period ends. If your company needs an invoice and hasn't received one, ask TaskFlow. A new invoice shows under **How to pay** and in the **Invoices** list, and company admins get it by email. Click its number to open it, then **Print or save as PDF**. The Khalti and eSewa buttons pay the invoice's amount. Once you pay, the invoice shows **Paid** with its receipt number. An unpaid invoice past its due date shows **Overdue**.
  - A banner at the top of every page tells everyone when the trial is running, the subscription is about to run out, or a payment is overdue.
  - If it isn't paid within 7 days of running out, TaskFlow becomes **read-only**: everyone can still sign in and see everything, but nothing can be changed until it's paid. Nothing is ever deleted.
- **When someone leaves and asks for their data** (Users page): first click **Deactivate** on their row. A **Personal data** button then appears with two choices:
  - **Download their data:** a ZIP with only that person's details, the tasks they created or were assigned, their logged time, their leave, their comments and the files they attached. Give it to them if they ask for a copy.
  - **Remove personal data:** deletes their name, email, phone, password and sign-in methods (Google, two-factor), plus their notifications, the tasks they watched, their leave and their saved filters. Their work stays (tasks, logged time, comments), shown as **Former employee** with a number, so your reports still add up. It can't be undone, so download their data first if they want a copy. Afterwards the row says "Personal data removed".
  - Both are written in the audit log. Older audit log entries keep the name or email they had at the time.
- **Download all your data** (bottom of Company Settings → **Your data**): click **Download all data** to get one ZIP file with everything your company has in TaskFlow. Use it as your own copy, or to move to another tool.
  - **Spreadsheets** (open in Excel): `people.csv`, `projects.csv`, `sprints.csv` (with retrospective notes), `tasks.csv` (status, who it's assigned to, dates, hours, story points, labels, checklist, custom fields), `time.csv` (logged hours), `leave.csv`, `comments.csv` and `attachments.csv`.
  - **Files:** every attached file, in the `attachments` folder, sorted by task number.
  - **What's left out:** deleted items.
  - **Times:** columns marked "(UTC)" are in UTC; other dates are plain calendar dates.
  - It works even when your subscription has run out and TaskFlow is read-only. Each download is written in the audit log.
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
- **Companies that sign themselves up:** when sign-up is on (README → "Company sign-up"), new companies can start a free trial from the sign-in page. Each one gets:
  - the usual statuses, priorities and features;
  - its first admin;
  - a trial of the sign-up plan.

  It shows up in **Companies** like the others, and its timeline says "(signed up)". With `Billing:NotifyEmail` set, you get an email for each sign-up. Give it a **web address** and look after it like any other company. To stop a fake sign-up, **Deactivate** it.
- **View as:** open a company read-only, to see what they see. Use the banner's **Exit** to leave.
- **Announcements** (sidebar): put a message at the top of every page, for example "TaskFlow will be down for maintenance on Saturday 10 PM – 11 PM".
  1. Write the **Message** (up to 500 characters).
  2. Choose **Show to**: **All companies**, or one company.
  3. Optionally set **From** and **Until**. Both are in UTC. Empty **From** means now; empty **Until** means until you end it.
  4. Tick **Warning (yellow)** for something important; otherwise it's blue.
  5. Click **Publish**.

  The list shows each announcement as **Showing**, **Planned** or **Ended**. **End now** takes it down for everyone. People can close an announcement for themselves with its **×**. You also see the "All companies" ones yourself, as a preview.
### Plans and billing

**Plans** (sidebar): what you sell.
- **Each plan has:**
  - a name;
  - how many active **people** and **projects** it allows (empty = unlimited);
  - a **price per month** and **per year**;
  - a **currency** (NPR, USD...). New plans start with the default currency from the `Billing:DefaultCurrency` setting; change it per plan.
- **Add a plan:** use the last row, then click **Add plan**.
- **Edit a plan:** change a row and click **Save**.
- **When changes apply:** a limit change applies to every company on the plan straight away; a price change from their next payment.
- **Stop offering a plan:** untick **Offered**. Companies already on it keep it.

**Give a company a plan:** on the company's **Edit** page:
- **Plan:** choose one.
- **Billing:** monthly or yearly.
- **Own limits (optional):** a special deal for that company only, replacing the plan's limits.
- **Trial:** a company that gets its first plan starts a **14-day free trial** automatically.
- **No plan:** a company with **No plan** is unlimited and never billed. Companies from before billing start this way.

**When a company hits a limit:** it can't add or reactivate people, or create projects, until it's under the limit again. It sees a message asking it to contact you. Lowering a limit never removes anything.

**Emails to you:** with the `Billing:NotifyEmail` setting (README → "Emails to you about companies"), you get an email whenever a company pays online, changes its plan or downloads all its data, with a link to its Billing page.

**Companies change plans themselves:** company admins can switch to any offered plan, monthly or yearly, from their Billing page (**Change plan**). The new limits apply at once, and the new price from their next payment. Open invoices at the old price are cancelled. A smaller plan is refused while they have more people or projects than it allows. Companies with **No plan** or **Own limits** can't switch themselves; they ask you. Each switch shows on their timeline as "Plan changed from ... by the company". To keep a plan out of the list, untick **Offered** on the Plans page.

**Billing page** (the **Billing** button on a company, or click it on the Usage page):
- **Status:**
  - **Trial** until the trial date.
  - **Paid until** the date the payments cover.
  - **Overdue:** after that, for 7 grace days.
  - **Read-only:** after the grace days. Everyone can still sign in and see everything, but nothing can be changed. Nothing is deleted; recording a payment turns it back on within a minute.
- **Record a payment** when a company pays you (bank transfer, eSewa, cash...):
  1. Check the **Amount** and **Currency**. They're filled in from the company's plan and billing cycle.
  2. Fill in the **Paid on** date and **How**, plus an optional **Reference** (transaction number).
  3. Click **Record payment**.

  The payment covers one month (or year). If they pay before the old period ends or within the grace days, it continues from the old date; otherwise it starts on the payment day.
- **Receipts:** every payment gets a numbered receipt (TF-00001...). Open it from the list, then **Print or save as PDF**.
- **Correct dates:** set the **Trial ends** or **Paid until** date by hand, for a longer trial, a free month, or fixing a mistake.
- **Timeline:** everything that happened, with who and when:
  - plan and billing changes;
  - trial started;
  - payments;
  - date corrections;
  - reminder emails sent.

**Send an invoice** (on the company's Billing page), for companies that need one before they pay:
1. Check the **Amount**. It starts at the plan price; lower it for a discount.
2. Set the **Due by** date. It starts at the date the current period ends.
3. Add a **Note** if you like, e.g. your bank details or their PO number.
4. Click **Send invoice**.

**Automatic invoices:** instead of sending each invoice yourself, TaskFlow can send them. Each company then gets an invoice for its plan's price a set number of days before its trial or paid period ends. The number of days is the `Billing:AutoInvoiceDays` setting (see the README). The **Send an invoice** box says whether automatic invoices are on. An automatic invoice works like one you send, and the timeline shows it as sent by "TaskFlow (automatic)". TaskFlow doesn't send one while the company already has an open invoice. It also won't send one again for a due date whose invoice you cancelled.

The invoice gets a number (INV-00001...) and appears on the company's Billing page. Their admins also get it by email when email is set up. Their Khalti and eSewa buttons charge its amount. The next payment marks it **Paid**, whether it's paid online or recorded by you. To withdraw an invoice, click **Cancel** next to it. Sending and cancelling both go on the timeline.

**Your details on invoices and receipts:** your business name, address, phone, PAN/VAT number and VAT rate come from the server settings (README → "Invoices and receipts"). With a VAT rate set, prices include VAT, and each invoice and receipt shows the taxable amount and the VAT. A company's own PAN/VAT number can be filled in on its **Edit** page, or by its admin in Company Settings.

**Khalti and eSewa payments:** once Khalti or eSewa is set up (see the README), company admins can pay online from their Billing page. These payments appear like any other, with **How** = Khalti or eSewa and the provider's transaction number as the reference. If the provider reports less than what's due (the open invoice, or else the plan's price), nothing is applied, and the timeline says so for you to check.

**Reminders:**
- **Before it runs out:** 7 days before a trial or paid period ends, the company's admins get an email, and again when the payment becomes overdue. This needs email to be set up.
- **Banner:** everyone in the company also sees a banner at the top:
  - throughout a trial;
  - in the last 7 days of a paid period;
  - while overdue;
  - while read-only.

**Usage** (sidebar): how much each company really uses TaskFlow, and where its billing stands.
- **At the top:**
  - money received this month (per currency);
  - who is overdue or read-only;
  - who renews, or whose trial ends, within 14 days.
- **Per company, least recently active first,** so you know who might need a call:
  - plan and billing status;
  - active people and projects against the limit (amber = at the limit);
  - tasks created in the last 7 and 30 days, with a small 8-week trend;
  - the last time anyone there signed in (amber after 14 quiet days).

Click a row to open the company's Billing page.
