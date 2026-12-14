package com.mangecosystem.mangjp.core

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.work.CoroutineWorker
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import com.mangecosystem.mangjp.MainActivity
import com.mangecosystem.mangjp.R
import java.util.concurrent.TimeUnit

object NotificationHelper {
    private const val CHANNEL_ID = "mangjp_reminders"

    fun ensureChannel(context: Context) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val channel = NotificationChannel(
                CHANNEL_ID,
                "Nhắc học & Ôn tập MăngJP",
                NotificationManager.IMPORTANCE_DEFAULT
            ).apply {
                description = "Thông báo từ chưa nhớ (SRS) và nhắc sắp đến giờ học tiếng Nhật"
            }
            val mgr = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            mgr.createNotificationChannel(channel)
        }
    }

    fun showNotification(context: Context, id: Int, title: String, body: String) {
        ensureChannel(context)
        val intent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val pi = PendingIntent.getActivity(
            context, id, intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val notif = NotificationCompat.Builder(context, CHANNEL_ID)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle(title)
            .setContentText(body)
            .setStyle(NotificationCompat.BigTextStyle().bigText(body))
            .setContentIntent(pi)
            .setAutoCancel(true)
            .build()

        val mgr = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        mgr.notify(id, notif)
    }

    fun schedulePeriodic(context: Context, intervalMinutes: Int) {
        val mins = intervalMinutes.coerceAtLeast(15).toLong()
        val req = PeriodicWorkRequestBuilder<ReminderWorker>(mins, TimeUnit.MINUTES).build()
        WorkManager.getInstance(context).enqueueUniquePeriodicWork(
            "mangjp_srs_reminder",
            ExistingPeriodicWorkPolicy.UPDATE,
            req
        )
    }
}

class ReminderWorker(
    appContext: Context,
    params: WorkerParameters
) : CoroutineWorker(appContext, params) {
    override suspend fun doWork(): Result {
        val store = DatabaseStore(applicationContext)
        val settings = store.loadSettings()
        val db = store.loadDatabase()
        val now = System.currentTimeMillis()

        if (settings.notificationsEnabled) {
            val summary = SpacedRepetitionEngine.getDueSummary(db.items, now)
            if (summary.totalDueCount > 0) {
                NotificationHelper.showNotification(
                    applicationContext,
                    1001,
                    "MăngJP — Nhắc ôn tập tiếng Nhật",
                    "Bạn có ${summary.forgottenCount} từ chưa nhớ và ${summary.memorizedDueCount} từ đến hạn ôn (SRS)!"
                )
            }
        }
        return Result.success()
    }
}
