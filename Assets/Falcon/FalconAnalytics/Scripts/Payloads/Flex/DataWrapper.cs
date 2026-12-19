using System;
using Falcon.FalconAnalytics.Scripts.Models.Messages.Interfaces;
using Falcon.FalconCore.Scripts.Repositories.News;
using Falcon.FalconCore.Scripts.Utils;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Scripting;

namespace Falcon.FalconAnalytics.Scripts.Payloads.Flex
{
    [Serializable]
    public class DataWrapper : LogWrapper
    {
        public long clientSendTime;
        public string @event;
        public string packageName = FDeviceInfoRepo.PackageName;
        public string platform = FDeviceInfoRepo.Platform;

        [Preserve]
        [JsonConstructor]
        public DataWrapper(string data, long clientSendTime, string @event) : base(data)
        {
            this.clientSendTime = clientSendTime;
            this.@event = @event;
        }

        [Preserve]
        public DataWrapper(IDataLog message) : this(message, message.Event)
        {
        }
        
        private DataWrapper(IDataLog message, string @event) : this(
            JsonUtil.ToJson(message.ToDictionary()), message.CreatedTime, @event)
        {
        }

        public override string URL => "https://dwhapi-v2.data4game.com/event-log-v2";

        protected override void ValidateResponse(string response)
        {
            if (string.Equals(response, "Request processed successfully.", StringComparison.Ordinal) ||
                string.Equals(response, "Request processed successfully.\n", StringComparison.Ordinal))
                AnalyticLogger.Instance.Info(@event + " has been sent successfully");
            else
            {
                var msg = @event + " has been sent failed with the response of: " + response;
#if UNITY_EDITOR
                // FishEatAll: package chưa đăng ký trên dashboard Falcon → trong Editor chỉ cảnh báo, không đỏ console (máy thật giữ LogError)
                if (response != null && response.Contains("Package not exist")) { Debug.LogWarning(msg); return; }
#endif
                Debug.LogError(msg);
            }
        }
    }
}