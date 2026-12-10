using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Geolocation;

namespace SysInfoWpf.Services;

public static class AreaService
{
	private static double _lat = double.NaN;

	private static double _lon = double.NaN;

	private static int _busy;

	private static volatile bool _offPending;

	public static string ConsentText
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return "Cho phép chia sẻ khu vực (xã / phường) ẩn danh?\n\nGiúp tác giả biết CA05 - Mở Rộng đang được dùng ở đâu. Windows có thể hỏi quyền vị trí. Máy chủ chỉ lưu TÊN xã / phường, tỉnh - không lưu toạ độ, địa chỉ hay tên bạn. Tắt bất cứ lúc nào trong Cài đặt.\n\nChọn No (Không) thì chỉ ước lượng tỉnh / thành phố theo IP như hiện nay.";
			}
			return "Share your area (ward / commune) anonymously?\n\nThis helps the author see where CA05 - Extended is used. Windows may ask for location permission. The server keeps only the ward / province NAME - never coordinates, an address or your name. You can turn this off any time in Settings.\n\nChoose No to share only the province / city estimated from your IP (as now).";
		}
	}

	public static async Task RefreshAsync()
	{
		if (AppSettings.ShareArea != "1" || Interlocked.Exchange(ref _busy, 1) != 0)
		{
			return;
		}
		try
		{
			GeolocationAccessStatus geolocationAccessStatus = await Geolocator.RequestAccessAsync();
			if (geolocationAccessStatus != GeolocationAccessStatus.Allowed)
			{
				Diag.Log("Area", "Info", "Windows không cho phép đọc vị trí (" + geolocationAccessStatus.ToString() + ") - chỉ dùng khu vực theo IP.");
				return;
			}
			BasicGeoposition? basicGeoposition = (await new Geolocator
			{
				DesiredAccuracy = PositionAccuracy.Default
			}.GetGeopositionAsync(TimeSpan.FromMinutes(30L), TimeSpan.FromSeconds(20L)))?.Coordinate?.Point?.Position;
			if (basicGeoposition.HasValue)
			{
				double num = Math.Round(basicGeoposition.Value.Latitude, 3);
				double num2 = Math.Round(basicGeoposition.Value.Longitude, 3);
				if (num != 0.0 || num2 != 0.0)
				{
					_lat = num;
					_lon = num2;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Area.Refresh", ex);
		}
		finally
		{
			Interlocked.Exchange(ref _busy, 0);
		}
	}

	internal static void WritePayload(Utf8JsonWriter w)
	{
		try
		{
			string shareArea = AppSettings.ShareArea;
			if (shareArea == "0" && !AppSettings.AreaOffSent)
			{
				w.WriteString("geo", "off");
				_offPending = true;
			}
			else if (!(shareArea != "1") && !double.IsNaN(_lat))
			{
				w.WriteStartObject("geo");
				w.WriteNumber("lat", Math.Round(_lat, 3));
				w.WriteNumber("lon", Math.Round(_lon, 3));
				w.WriteEndObject();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Area.Payload", ex);
		}
	}

	internal static void OnSyncOk()
	{
		if (!_offPending)
		{
			return;
		}
		_offPending = false;
		try
		{
			AppSettings.AreaOffSent = true;
		}
		catch (Exception ex)
		{
			Diag.Silent("Area.Commit", ex);
		}
	}
}
